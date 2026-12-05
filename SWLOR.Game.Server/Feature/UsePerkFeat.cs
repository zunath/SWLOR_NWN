using System.Collections.Generic;
using System.Numerics;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.Bioware;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using SWLOR.Game.Server.Composition;
using static SWLOR.Game.Server.Composition.GameServices;
using static SWLOR.Game.Server.Domain.Combat.CombatQueuedWeaponAbilityService;

namespace SWLOR.Game.Server.Feature
{
    public static class UsePerkFeat
    {
        private const string HeldHostileAbilityPressName = "HELD_HOSTILE_ABILITY_PRESS";

        private static (uint Target, Location TargetLocation) ResolveAbilityTarget(
            uint activator,
            uint target,
            Location targetLocation,
            AbilityDetail ability)
        {
            if (!ability.UsesActiveAttackTarget)
                return (target, targetLocation);

            var attackTarget = GetAttackTarget(activator);
            if (!GetIsObjectValid(attackTarget))
                return (OBJECT_INVALID, targetLocation);

            return (attackTarget, GetLocation(attackTarget));
        }

        /// <summary>
        /// Interrupts a cast or channel because an interrupting attack hit its creature, and shows nearby players it worked.
        /// </summary>
        public static bool InterruptAbilityActivationFromHit(uint target)
        {
            if (!AbilityInterruption.InterruptAbilityActivation(target))
                return false;

            Messaging.FloatTextNearbyToPlayers(target, ColorToken.Combat("Interrupted!"));
            return true;
        }

        /// <summary>
        /// When a creature uses any feat, this will check and see if the feat is registered with the perk system.
        /// If it is, requirements to use the feat will be checked and then the ability will activate.
        /// If there are errors at any point in this process, the creature will be notified and the execution will end.
        /// </summary>
        [NWNEventHandler(ScriptName.OnFeatUseBefore)]
        public static void UseFeat()
        {
            var activator = OBJECT_SELF;
            var target = StringToObject(EventsPlugin.GetEventData("TARGET_OBJECT_ID"));
            var targetArea = StringToObject(EventsPlugin.GetEventData("AREA_OBJECT_ID"));
            var targetPosition = Vector3(
                (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_X")),
                (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_Y")),
                (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_Z"))
            );

            // If we have a valid target, use its position
            if (GetIsObjectValid(target))
            {
                targetPosition = GetPosition(target);
            }

            var targetLocation = Location(targetArea, targetPosition, 0.0f);

            var feat = (FeatType)Convert.ToInt32(EventsPlugin.GetEventData("FEAT_ID"));
            if (QuickCastFeatMap.IsAlias(feat))
            {
                EventsPlugin.SkipEvent();
                if (!QuickCast.TryCast(activator, feat, out var error) && !string.IsNullOrWhiteSpace(error))
                    SendMessageToPC(activator, error);
                return;
            }
            if (GameServices.Performance.IsModeFeat(activator, feat))
            {
                EventsPlugin.SkipEvent();
                GameServices.Performance.HandleInput(activator, feat);
                return;
            }
            TryUseAbility(activator, target, feat, targetLocation, true);
        }

        public static bool TryUseAbility(
            uint activator,
            uint target,
            FeatType feat,
            Location targetLocation,
            bool skipNativeEvent = false)
        {
            if (!AbilityCatalog.IsFeatRegistered(feat))
                return false;

            var ability = AbilityCatalog.GetAbilityDetail(feat);
            if (skipNativeEvent)
                EventsPlugin.SkipEvent();

            (target, targetLocation) = ResolveAbilityTarget(
                activator,
                target,
                targetLocation,
                ability);

            // Creature cannot use the feat.
            var effectivePerkLevel =
                ability.EffectiveLevelPerkType == PerkType.Invalid
                    ? 1 // If there's not an associated perk, default level to 1.
                    : Perk.GetPerkLevel(activator, ability.EffectiveLevelPerkType);

            // Weapon abilities are queued for the next time the activator's attack lands on an enemy.
            if (ability.ActivationType == AbilityActivationType.Weapon)
            {
                if (AbilityActivation.CanUseAbility(activator, target, feat, effectivePerkLevel, targetLocation))
                {
                    if (HoldForHostileAbilityDelay(activator, target, feat, targetLocation, ability))
                        return true;

                    GameServices.CombatQueuedAbilityBonus.ClearQueuedWeaponAbilityActivationBonuses(activator);
                    var executeQueue = ability.ActivationAction == null ||
                                       ability.ActivationAction.Invoke(
                                           activator,
                                           target,
                                           ability.AbilityLevel,
                                           targetLocation);
                    if (!executeQueue)
                    {
                        GameServices.CombatQueuedAbilityBonus.ClearQueuedWeaponAbilityActivationBonuses(activator);
                        GameServices.CombatQueuedAbilityBonus.ClearQueuedWeaponAbilityAttemptBonuses(activator);
                        AbilityActivationSteps.ClearAbilityActivationIdleSnapshots(activator);
                        return true;
                    }

                    if(ability.DisplaysActivationMessage)
                        Messaging.SendMessageNearbyToPlayers(
                            activator,
                            receiver => $"{PlayerName.GetDisplayName(receiver, activator)} queues {ability.Name} for the next attack.");
                    QueueWeaponAbility(activator, target, ability, feat);
                    GameServices.CombatAbilityActivation.TrackQueuedWeaponAbilityUse(activator, ability);
                    return true;
                }
            }
            // All other abilities are funneled through the same process.
            else
            {
                if (AbilityActivation.CanUseAbility(activator, target, feat, effectivePerkLevel, targetLocation))
                {
                    if (HoldForHostileAbilityDelay(activator, target, feat, targetLocation, ability))
                        return true;

                    if (GetIsObjectValid(target) && target != activator)
                    {
                        if (ability.DisplaysActivationMessage)
                            Messaging.SendMessageNearbyToPlayers(
                                activator,
                                receiver => $"{PlayerName.GetDisplayName(receiver, activator)} readies {ability.Name} on {PlayerName.GetDisplayName(receiver, target)}.");
                    }
                    else
                    {
                        if (ability.DisplaysActivationMessage)
                            Messaging.SendMessageNearbyToPlayers(
                                activator,
                                receiver => $"{PlayerName.GetDisplayName(receiver, activator)} readies {ability.Name}.");
                    }

                    AbilityCastStart.ActivateAbility(activator, target, feat, ability, targetLocation);
                    return true;
                }
            }

            if (CombatRecorder.IsRecording)
                CombatRecordAbility.RecordAbilityDenied(activator, target, ability, feat, AbilityActivation.GetLastActivationDenialReason(), false);
            return false;
        }

        /// <summary>
        /// Holds a hostile ability used during the shared hostile ability delay and uses it when the
        /// delay ends, so a quick second press isn't refused. A later press replaces the held one, which
        /// is checked again when it is used. A hostile ability used outside the delay starts it.
        /// </summary>
        /// <returns>true if the ability is held, false if it can be used now.</returns>
        private static bool HoldForHostileAbilityDelay(
            uint activator,
            uint target,
            FeatType feat,
            Location targetLocation,
            AbilityDetail ability)
        {
            if (!ability.IsHostileAbility)
                return false;

            // Every hostile press replaces a held one, including one whose delay ended a moment
            // before its timer ran.
            var press = GetLocalInt(activator, HeldHostileAbilityPressName) + 1;
            SetLocalInt(activator, HeldHostileAbilityPressName, press);

            var remaining = HostileAbilityDelay.GetRemainingSeconds(activator);
            if (remaining <= 0f)
            {
                HostileAbilityDelay.Start(activator);
                return false;
            }

            AssignCommand(activator, () => DelayCommand(remaining, () =>
            {
                if (GetLocalInt(activator, HeldHostileAbilityPressName) == press)
                    TryUseAbility(activator, target, feat, targetLocation);
            }));
            return true;
        }

        /// <summary>
        /// Handles queuing a weapon ability for the activator's next attack.
        /// Local variables are set on the activator which are picked up the next time the activator's weapon hits a target.
        /// If the activator does not hit a target within 30 seconds, the queued ability wears off automatically.
        /// Requirement reductions (FP, STM, etc) are applied as soon as the ability is queued.
        /// </summary>
        /// <param name="activator">The creature activating the ability.</param>
        /// <param name="ability">The ability details</param>
        /// <param name="feat">The feat being activated</param>
        private static void QueueWeaponAbility(uint activator, uint target, AbilityDetail ability, FeatType feat)
        {
            if (CombatRecorder.IsRecording)
                CombatRecordAbility.RecordAbilityQueued(activator, target, ability, feat);

            AbilityImpactState.RemoveQueuedWeaponAttack(activator);
            AbilityImpactState.RemoveQueuedWeaponTraits(activator);
            var abilityId = Guid.NewGuid().ToString();
            var resumeAttackTarget = AbilityActivationSteps.GetResumeAttackTarget(activator, target, ability);

            CombatQueuedWeaponAbility.RestoreQueuedAbilityFeedback(activator);

            // Assign local variables which will be picked up on the next weapon OnHit event by this player.
            SetLocalString(activator, ActiveAbilityIdName, abilityId);
            SetLocalInt(activator, ActiveAbilityFeatIdName, (int)feat);
            SetLocalInt(activator, ActiveAbilityEffectivePerkLevelName, ability.AbilityLevel);
            CombatQueuedWeaponAbility.SuppressQueuedAbilityFeedback(activator);

            QueuedAttackAnimation.Begin(activator, AbilityAnimationBinding.QueuedClip(ability, activator));

            var weaponTraits = PairedRangedTraits.CaptureWeaponAbility(activator, ability);
            if (weaponTraits != null) AbilityImpactState.SetQueuedWeaponTraits(activator, weaponTraits);

            AbilityActivationSteps.ApplyRequirementEffects(activator, target, ability, feat);
            PairedRangedTraits.CommitWeaponAbility(activator, ability, weaponTraits);

            var abilityRecastDelay = GameServices.CombatAbilityBonus.ApplyAbilityRecastDelayModifiers(
                activator,
                ability,
                ability.RecastDelay?.Invoke(activator) ?? 0.0f);
            Recast.ApplyRecastDelay(activator, ability.RecastGroup, abilityRecastDelay);

            // Activator must attack within 30 seconds after queueing or else it wears off.
            DelayCommand(30.0f, () =>
            {
                CombatWeaponAbilityDequeue.DequeueWeaponAbility(activator, ability.DisplaysActivationMessage, abilityId);
            });

            // Weapon abilities are queued for the next hit, so AI users need to resume attacking.
            AbilityActivationSteps.ResumeAttackAfterDelay(activator, resumeAttackTarget, 0.1f);
        }

        /// <summary>
        /// When a player's weapon hits a target, if an ability is queued, that ability will be executed.
        /// </summary>
        [NWNEventHandler(ScriptName.OnItemHit)]
        public static void ProcessQueuedWeaponAbility()
        {
            ResolveQueuedWeaponAbilityHit(OBJECT_SELF, GetSpellTargetObject(), GetSpellCastItem());
        }

        /// <summary>Shared native/scripted weapon-hit entry point; the reserved launcher owns the ability.</summary>
        public static void ResolveQueuedWeaponAbilityHit(uint activator, uint target, uint item)
            => ResolveQueuedWeaponAbilityHitCore(activator, target, item, null, null, null);

        /// <summary>Captures one launched replacement without allowing its arrival to consume a later queue.</summary>
        public static Action CaptureQueuedWeaponAbilityHit(uint activator, uint target, uint item, Action beforeImpact = null)
        {
            if (!GetIsObjectValid(activator) ||
                !AbilityImpactState.TryGetQueuedWeaponAttack(activator, out var reservation)) return null;
            var abilityId = GetLocalString(activator, ActiveAbilityIdName);
            if (string.IsNullOrWhiteSpace(abilityId)) return null;
            var launchArea = GetArea(activator);
            return () =>
            {
                if (!AbilityImpactState.TryGetQueuedWeaponAttack(activator, out var currentReservation) ||
                    !ReferenceEquals(currentReservation, reservation)) return;
                if (!GetIsObjectValid(activator))
                {
                    AbilityImpactState.RemoveQueuedWeaponAttack(activator);
                    return;
                }
                if (GetLocalString(activator, ActiveAbilityIdName) != abilityId) return;
                if (GetIsDead(activator) || GetCurrentHitPoints(activator) <= 0 || GetArea(activator) != launchArea ||
                    !GetIsObjectValid(target) || GetIsDead(target) || GetArea(target) != launchArea)
                {
                    // The readied ability remains available after a discarded projectile,
                    // but its old launcher must not reserve every later attack.
                    AbilityImpactState.RemoveQueuedWeaponAttack(activator);
                    return;
                }
                ResolveQueuedWeaponAbilityHitCore(activator, target, item, abilityId, reservation, beforeImpact);
            };
        }

        private static void ResolveQueuedWeaponAbilityHitCore(uint activator, uint target, uint item,
            string expectedAbilityId, AbilityQueuedWeaponAttack expectedReservation, Action beforeImpact)
        {
            if (!GetIsObjectValid(activator)) return;
            if (expectedAbilityId != null && GetLocalString(activator, ActiveAbilityIdName) != expectedAbilityId) return;

            var targetLocation = GetLocation(target);

            if (expectedReservation != null &&
                (!AbilityImpactState.TryGetQueuedWeaponAttack(activator, out var currentReservation) ||
                 !ReferenceEquals(currentReservation, expectedReservation))) return;
            if (AbilityImpactState.TryGetQueuedWeaponAttack(activator, out var reservation))
            {
                if (reservation.Weapon != item &&
                    (reservation.Projectile == OBJECT_INVALID || reservation.Projectile != item))
                    return;

                // Ability damage and scaling come from the launcher, even when its projectile
                // delivered the callback. Another hand's item cannot consume this reservation.
                item = reservation.Weapon;
            }

            // If this method was triggered by our own armor (from getting hit), return.
            if (GetBaseItemType(item) == BaseItem.Armor) return;

            var activeAbilityEffectivePerkLevel = GetLocalInt(activator, ActiveAbilityEffectivePerkLevelName);

            if (!CombatQueuedWeaponAbility.TryGetQueuedWeaponAbility(activator, out var abilityDetail))
                return;

            var activeWeaponAbility = (FeatType)GetLocalInt(activator, ActiveAbilityFeatIdName);
            if (!GameServices.CombatQueries.CanItemTriggerWeaponAbility(item, abilityDetail.SkillType))
                return;

            beforeImpact?.Invoke();
            AbilityActivationSteps.HandleStealthBreaking(activator, abilityDetail);
            var impactEnded = false;
            using var recorderAttribution = CombatRecorder.BeginAbilityAttribution(activator, abilityDetail, activeWeaponAbility);
            try
            {
                AbilityImpactState.TryGetQueuedWeaponTraits(activator, out var weaponTraits);
                // Ranged item_on_hit arrives through ammunition. The reserved attack
                // weapon, rather than that projectile, owns this activation's budget.
                if (weaponTraits != null && reservation != null)
                    weaponTraits.PrimaryWeapon = reservation.Weapon;
                AbilityImpactLifecycle.BeginAbilityImpact(activator, abilityDetail, triggeringWeapon: item,
                    triggeringWeaponDamage: reservation?.TriggeringWeaponDamage,
                    triggeringWeaponDamageType: reservation?.TriggeringWeaponDamageType,
                    weaponTraits: weaponTraits);
                abilityDetail.ImpactAction?.Invoke(activator, target, activeAbilityEffectivePerkLevel, targetLocation);
                var summary = AbilityImpactLifecycle.EndAbilityImpact(activator);
                impactEnded = true;
                if (CombatRecorder.IsRecording)
                    CombatRecordAbility.RecordAbilityImpact(activator, target, targetLocation, abilityDetail, activeWeaponAbility, summary);
                GameServices.CombatAbilityActivation.ApplyAbilityActivatedEffects(activator, target, activeWeaponAbility, abilityDetail, summary);
                GameServices.CombatAbilityHitRiders.ApplyAbilityImpactEffects(activator, summary);

                if (!GetIsPC(activator))
                {
                    GameServices.MimicryWitness.OnCreatureAbilityUsed(activator, activeWeaponAbility);
                }
            }
            finally
            {
                if (!impactEnded)
                {
                    AbilityImpactLifecycle.AbortAbilityImpact(activator);
                }

                GameServices.CombatResources.CompleteAbilityStaminaCostContext(activator, abilityDetail);
                AbilityImpactState.RemoveQueuedWeaponAttack(activator);
                AbilityImpactState.RemoveQueuedWeaponTraits(activator);
                QueuedAttackAnimation.Stop(activator);
                DeleteLocalString(activator, ActiveAbilityIdName);
                DeleteLocalInt(activator, ActiveAbilityFeatIdName);
                DeleteLocalInt(activator, ActiveAbilityEffectivePerkLevelName);
                DelayCommand(0.2f, () => CombatQueuedWeaponAbility.RestoreQueuedAbilityFeedbackIfNoQueuedAbility(activator));
            }
        }
    }
}
