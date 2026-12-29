using System;
using System.Collections.Generic;
using SWLOR.Game.Server.Core.Bioware;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using NumericsVector3 = System.Numerics.Vector3;

namespace SWLOR.Game.Server.Feature.AbilityDefinition.Force
{
    public sealed class ThrowLightsaberAbilityDefinition : IAbilityListDefinition
    {
        private const float RangeMeters = 15f;
        private const float PathWidthMeters = 2.5f;
        private const float PathBoundaryToleranceMeters = 0.001f;
        // The authored clip reaches the cocked throwing pose here. The cast ends in that pose, and the native throw
        // starts from it only once the cast has completed, so an interrupted or refused cast never throws.
        private const float WindupSeconds = 0.15f;
        // The native throw at double speed, from leaving the hand to being back in it, with a margin for the network.
        private const float ThrowSeconds = 2.3f;

        public Dictionary<FeatType, AbilityDetail> BuildAbilities()
        {
            var builder = new AbilityBuilder();

            ThrowLightsaber1(builder);
            ThrowLightsaber2(builder);
            ThrowLightsaber3(builder);

            return builder.Build();
        }

        private static void ThrowLightsaber1(AbilityBuilder builder)
        {
            ConfigureThrowLightsaber(builder, FeatType.ThrowLightsaber1, Spell.ThrowLightsaber1, "Throw Lightsaber I", 1, 10, 2, 1, 1);
        }

        private static void ThrowLightsaber2(AbilityBuilder builder)
        {
            ConfigureThrowLightsaber(builder, FeatType.ThrowLightsaber2, Spell.ThrowLightsaber2, "Throw Lightsaber II", 2, 20, 4, 1, 2);
        }

        private static void ThrowLightsaber3(AbilityBuilder builder)
        {
            ConfigureThrowLightsaber(builder, FeatType.ThrowLightsaber3, Spell.ThrowLightsaber3, "Throw Lightsaber III", 3, 30, 5, 2, 3);
        }

        private static void ConfigureThrowLightsaber(
            AbilityBuilder builder,
            FeatType feat,
            Spell spell,
            string name,
            int level,
            int baseDamage,
            int fp,
            int stamina,
            int maxTargets)
        {
            builder
                .Create(feat, PerkType.ThrowLightsaber)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_ThrowLightsaber)
                .Name(name)
                .Level(level)
                .HasActivationDelay(1.5f)
                .HasRecastDelay(RecastGroup.ThrowLightsaber, 12f)
                .SkillType(SkillType.Force)
                .CombatImpactDamageAbility(AbilityType.Willpower)
                .UsesImpactAnimation(Animation.SaberThrow)
                .PreservesNativeAnimationChoreography()
                .ReleasesAuthoredAnimationAtCastEnd(WindupSeconds)
                // Reserve the native start, one loop, and end for tester replay timing.
                .UsesNativeAnimationPreview(Animation.SaberThrow, 3.833f, 2f)
                .DisplaysVisualEffectWhenActivating()
                .IsAreaAbility()
                .HasTargetingLine(
                    spell,
                    RangeMeters,
                    PathWidthMeters,
                    AbilityTargetingFlags.HarmsEnemies | AbilityTargetingFlags.OriginOnSelf)
                .HasMaxRange(RangeMeters)
                .RequiresTarget()
                .HasCustomValidation(ValidateWeapon)
                .HasImpactAction((activator, target, _, targetLocation) =>
                    ApplyThrowLightsaber(activator, target, targetLocation, name, baseDamage, maxTargets))
                .IsCastedAbility()
                .IsHostileAbility()
                .BreaksStealth()
                .RequirementFP(fp)
                .RequirementStamina(stamina);
        }

        private static void ApplyThrowLightsaber(
            uint activator,
            uint target,
            Location targetLocation,
            string abilityName,
            int baseDamage,
            int maxTargets)
        {
            // Faces along the same line the damage below uses.
            FaceThrowLine(activator, target, targetLocation);

            var weaponDamageAdjustment = GetEquippedWeaponDamageAdjustment(activator);
            var foundTarget = false;
            var dealtDamage = false;
            // Assigned before the damage, so damage that a target's reaction returns to the caster lands after it.
            PlayThrowLightsaberAnimation(activator, () => dealtDamage);
            foreach (var hitTarget in GetPathTargets(activator, target, targetLocation, maxTargets))
            {
                foundTarget = true;
                dealtDamage |= Ability.ApplyCombatImpact(
                    activator,
                    hitTarget,
                    GetLocation(hitTarget),
                    SkillType.Force,
                    baseDamage,
                    0,
                    null,
                    false,
                    Array.Empty<Type>(),
                    damageType: CombatDamageType.Physical,
                    targetVisualEffect: VisualEffect.Vfx_Imp_Pulse_Negative,
                    baseDamageAdjustment: weaponDamageAdjustment,
                    playImpactAnimation: false) > 0;
            }

            if (!foundTarget)
            {
                Messaging.SendMessageNearbyToPlayers(
                    activator,
                    receiver => Combat.BuildAbilityNoTargetCombatLogMessage(
                        receiver,
                        activator,
                        abilityName),
                    60f);
            }
        }

        private static void FaceThrowLine(uint activator, uint target, Location targetLocation)
        {
            if (GetIsObjectValid(target) && target != activator)
            {
                BiowarePosition.TurnToFaceObject(target, activator);
            }
            else if (GetIsObjectValid(GetAreaFromLocation(targetLocation)))
            {
                BiowarePosition.TurnToFaceLocation(targetLocation, activator);
            }
        }

        /// <param name="dealtDamage">Read when the assigned command runs, after the calling script has resolved every hit.</param>
        private static void PlayThrowLightsaberAnimation(uint activator, Func<bool> dealtDamage)
        {
            AssignCommand(activator, () =>
            {
                // A target's reaction can knock the caster down before this runs. A queued throw could then play later.
                if (GetIsDead(activator) || GetCurrentHitPoints(activator) <= 0 || Ability.IsIncapacitated(activator))
                {
                    NamedAnimation.EndWindup(activator);
                    return;
                }

                // The windup is paced far past the cast, and would hold the queued throw until it ran out.
                // Damage puts the caster in combat, which takes a two-handed weapon off the shoulder. A miss does not, and
                // the throw would leave from there, over the caster's head.
                NamedAnimation.ReplaceWindup(
                    activator, () => ActionPlayAnimation(Animation.SaberThrow, 2), dealtDamage() ? 0f : ThrowSeconds);
            });
        }

        private static IEnumerable<uint> GetPathTargets(
            uint activator,
            uint target,
            Location targetLocation,
            int maxTargets)
        {
            return AbilityTargeting.GetHostileTargetsNearLocation(
                activator,
                GetLocation(activator),
                RangeMeters,
                maxTargets,
                target,
                candidate => candidate == target || IsTargetAlongPath(activator, target, targetLocation, candidate));
        }

        private static bool IsTargetAlongPath(uint activator, uint target, Location targetLocation, uint candidate)
        {
            var origin = GetPosition(activator);
            var destination = GetIsObjectValid(target)
                ? GetPosition(target)
                : GetPositionFromLocation(targetLocation);
            return IsPositionAlongPath(origin, destination, GetPosition(candidate));
        }

        private static bool IsPositionAlongPath(
            NumericsVector3 origin,
            NumericsVector3 destination,
            NumericsVector3 candidate)
        {
            var path = destination - origin;
            var pathLength = path.Length();
            if (pathLength <= 0.01f)
                return false;

            pathLength = Math.Min(pathLength, RangeMeters);
            var direction = NumericsVector3.Normalize(path);
            var toCandidate = candidate - origin;
            var distanceAlongPath = NumericsVector3.Dot(toCandidate, direction);
            if (distanceAlongPath < -PathBoundaryToleranceMeters ||
                distanceAlongPath > pathLength + PathBoundaryToleranceMeters)
                return false;

            var closestPoint = origin + direction * distanceAlongPath;
            var lateralDistance = (candidate - closestPoint).Length();
            return lateralDistance <= PathWidthMeters * 0.5f + PathBoundaryToleranceMeters;
        }

        private static Func<uint, int> GetEquippedWeaponDamageAdjustment(uint activator)
        {
            var weapon = GetEquippedWeapon(activator);
            var damage = GetIsObjectValid(weapon)
                ? WeaponDamage.GetEffectiveDMG(activator, weapon)
                : 0;

            return damage <= 0
                ? null
                : _ => damage;
        }

        private static uint GetEquippedWeapon(uint activator)
        {
            var rightHand = GetItemInSlot(InventorySlot.RightHand, activator);
            if (Item.IsBaseItemType(rightHand, Item.WeaponBaseItemTypes))
                return rightHand;

            var leftHand = GetItemInSlot(InventorySlot.LeftHand, activator);
            if (Item.IsBaseItemType(leftHand, Item.WeaponBaseItemTypes))
                return leftHand;

            return OBJECT_INVALID;
        }

        private static string ValidateWeapon(uint activator, uint target, int effectivePerkLevel, Location targetLocation)
        {
            return GetIsObjectValid(GetEquippedWeapon(activator))
                ? string.Empty
                : "An equipped weapon is required.";
        }
    }
}
