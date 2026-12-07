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

                    return AbilityWeaponUse.QueueReadiedWeaponAbility(activator, target, feat, targetLocation, ability);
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
    }
}
