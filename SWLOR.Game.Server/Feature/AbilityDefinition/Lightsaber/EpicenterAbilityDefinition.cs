using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using System;
using System.Collections.Generic;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.AbilityDefinition.Lightsaber
{
    public class EpicenterAbilityDefinition : WeaponActiveAbilityDefinitionBase, IAbilityListDefinition
    {
        public Dictionary<FeatType, AbilityDetail> BuildAbilities()
        {
            var builder = new AbilityBuilder();

            ConfigureWeaponAbility(
                builder.Create(FeatType.Epicenter1, PerkType.Epicenter)
                    .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_Epicenter)
                    .UsesAuthoredAnimationAtImpact()
                    .Name("Epicenter")
                    .Level(1)
                    .HasRecastDelay(RecastGroup.Capstone, 90.0f),
                SkillType.Lightsaber,
                25,
                6,
                typeof(KnockdownStatusEffect),
                null,
                10,
                18,
                2.0f,
                true,
                true,
                false,
                Spell.Epicenter1,
                AbilityTargetingShapeType.Sphere,
                6.0f,
                0.0f,
                AbilityTargetingFlags.HarmsEnemies | AbilityTargetingFlags.OriginOnSelf,
                Animation.DoubleStrike,
                0.0f,
                AbilityType.Invalid,
                new WeaponAbilityProfile
                {
                    MaximumAreaTargets = 5,
                    DamageType = CombatDamageType.Force,
                    ExtraDamageTargetStatusEffect = typeof(SunderStatusEffect),
                    ExtraDamageIfTargetStatusEffect = 40,
                    // Sunder has its own duration so a hit never cuts a longer Sunder down to the Knockdown's 6 seconds.
                    ConditionalTargetStatusEffect = typeof(SunderStatusEffect),
                    ConditionalTargetStatusDurationSeconds = 30
                });

            return builder.Build();
        }
    }
}
