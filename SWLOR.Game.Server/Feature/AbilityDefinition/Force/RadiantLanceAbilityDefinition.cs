using System;
using System.Collections.Generic;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.Game.Server.Service.TelegraphService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Feature.AbilityDefinition.Force
{
    public sealed class RadiantLanceAbilityDefinition : IAbilityListDefinition
    {
        private const float LineLengthMeters = 8f;
        private const float LineWidthMeters = 2.5f;
        private const int Rank1BaseDamage = 16;
        private const int Rank2BaseDamage = 30;
        private const int Rank3BaseDamage = 44;
        // The hands finish their thrust 1.1 seconds into the clip.
        private const float ReleaseSeconds = 1.1f;

        public Dictionary<FeatType, AbilityDetail> BuildAbilities()
        {
            var builder = new AbilityBuilder();

            RadiantLance1(builder);
            RadiantLance2(builder);
            RadiantLance3(builder);

            return builder.Build();
        }

        private static void RadiantLance1(AbilityBuilder builder)
        {
            ConfigureRadiantLance(
                builder,
                FeatType.RadiantLance1,
                Spell.RadiantLance1,
                "Radiant Lance I",
                1,
                Rank1BaseDamage,
                4,
                15f);
        }

        private static void RadiantLance2(AbilityBuilder builder)
        {
            ConfigureRadiantLance(
                builder,
                FeatType.RadiantLance2,
                Spell.RadiantLance2,
                "Radiant Lance II",
                2,
                Rank2BaseDamage,
                6,
                15f);
        }

        private static void RadiantLance3(AbilityBuilder builder)
        {
            ConfigureRadiantLance(
                builder,
                FeatType.RadiantLance3,
                Spell.RadiantLance3,
                "Radiant Lance III",
                3,
                Rank3BaseDamage,
                7,
                18f);
        }

        private static void ConfigureRadiantLance(
            AbilityBuilder builder,
            FeatType feat,
            Spell spell,
            string name,
            int level,
            int baseDamage,
            int fp,
            float cooldown)
        {
            builder
                .Create(feat, PerkType.RadiantLance)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.None)
                .DisplaysVisualEffectOnDamage(VisualEffect.Vfx_Imp_Sunstrike)
                .ReleasesAuthoredAnimationAtCastEnd(ReleaseSeconds)
                .Name(name)
                .Level(level)
                .HasActivationDelay(1.5f)
                .HasRecastDelay(RecastGroup.RadiantLance, cooldown)
                .SkillType(SkillType.Force)
                .CombatImpactDamageAbility(AbilityType.Willpower)
                .UsesAnimation(Animation.CastOutAnimation)
                .DisplaysVisualEffectWhenActivating()
                .PlaysSoundOnImpact("ksfx_beam")
                .IsAreaAbility()
                .HasMaxRange(LineLengthMeters)
                .HasTargetingLine(
                    spell,
                    LineLengthMeters,
                    LineWidthMeters,
                    AbilityTargetingFlags.HarmsEnemies | AbilityTargetingFlags.OriginOnSelf)
                .HasImpactAction((activator, target, _, targetLocation) =>
                    ApplyRadiantLance(activator, target, targetLocation, baseDamage, level))
                .IsCastedAbility()
                .IsHostileAbility()
                .BreaksStealth()
                .RequirementFP(fp);
        }

        private static void ApplyRadiantLance(uint activator, uint target, Location targetLocation, int baseDamage, int level)
        {
            Ability.ApplyTelegraphedCombatImpact(
                activator,
                target,
                targetLocation,
                SkillType.Force,
                baseDamage,
                0,
                null,
                CombatImpactAreaShape.Line,
                0.25f,
                LineLengthMeters,
                LineWidthMeters,
                Array.Empty<Type>(),
                damageType: CombatDamageType.Force,
                targetVisualEffect: VisualEffect.None,
                areaVisualEffect: VisualEffect.None,
                onGeometryResolved: geometry =>
                {
                    if (level == 3)
                        LaunchRadiantLance(activator, geometry);
                },
                playImpactAnimation: false);
        }

        private static System.Numerics.Vector3 GetProjectileEndpoint(TelegraphGeometry geometry)
        {
            return geometry.Position + new System.Numerics.Vector3(
                (float)Math.Cos(geometry.Rotation) * geometry.Size.X,
                (float)Math.Sin(geometry.Rotation) * geometry.Size.X, 0f);
        }

        private static void LaunchRadiantLance(uint activator, TelegraphGeometry geometry)
        {
            var endLocation = Location(geometry.Area, GetProjectileEndpoint(geometry), 0f);

            // Always show the full damage line, even when the selected creature is nearer.
            var projectileTarget = CreateObject(ObjectType.Placeable, "plc_invisobj", endLocation);
            if (!GetIsObjectValid(projectileTarget))
                return;

            SetPlotFlag(projectileTarget, true);
            SetUseableFlag(projectileTarget, false);
            DestroyObject(projectileTarget, 3f);

            AssignCommand(activator, () => ApplyEffectToObject(
                DurationType.Instant,
                EffectVisualEffect(VisualEffect.Vfx_Imp_Mirv_BoltGlory),
                projectileTarget));
        }
    }
}
