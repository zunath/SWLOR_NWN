using System;
using System.Collections.Generic;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.StatService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.AbilityDefinition
{
    public static class LeadershipAbilityEffects
    {
        private const float BaseCommandRadius = 5f;

        public static float GetLeadershipCommandRadius(uint activator)
        {
            return ApplyLeadershipCommandRadiusBonus(activator, BaseCommandRadius);
        }

        public static float ApplyLeadershipCommandRadiusBonus(uint activator, float baseRadius)
        {
            return baseRadius + Stat.GetStatAdjustment(activator, StatType.LeadershipCommandRadiusBonusMeters);
        }

        public static bool ToggleVanguardCommandAura(uint activator, StatType auraLevelStatType, params Type[] statusEffectTypes)
        {
            return ToggleLeadershipAura(activator, auraLevelStatType, statusEffectTypes);
        }

        public static bool ToggleFieldStewardAura(uint activator, StatType auraLevelStatType, params Type[] statusEffectTypes)
        {
            return ToggleLeadershipAura(activator, auraLevelStatType, statusEffectTypes);
        }

        public static float ApplyLeadershipCommandDurationBonus(uint activator, float durationSeconds)
        {
            var baseBonus = Stat.GetStatAdjustment(activator, StatType.LeadershipCommandDurationBonusBaseSeconds);
            var maximumBonus = Stat.GetStatAdjustment(activator, StatType.LeadershipCommandDurationBonusMaximumSeconds);
            if (maximumBonus <= 0)
                return durationSeconds;

            var bonusSeconds = maximumBonus > baseBonus
                ? AbilityEffectScaling.ScaleValueBySourceSocial(activator, baseBonus, maximumBonus)
                : baseBonus;

            return durationSeconds + bonusSeconds;
        }

        public static float ApplyFieldStewardDurationBonus(uint activator, float durationSeconds)
        {
            return durationSeconds + Stat.GetStatAdjustment(activator, StatType.FieldStewardDurationBonusSeconds);
        }

        public static float ApplyFieldStewardCommandDurationBonus(uint activator, float durationSeconds)
        {
            durationSeconds = ApplyLeadershipCommandDurationBonus(activator, durationSeconds);
            return ApplyFieldStewardDurationBonus(activator, durationSeconds);
        }

        public static void ApplyTriageProtocol(uint activator, uint target, float durationSeconds)
        {
            var level = Stat.GetStatAdjustment(activator, StatType.FieldStewardTriageProtocolLevel);
            if (level <= 0)
                return;

            var statusEffect = level >= 2
                ? typeof(TriageProtocol2StatusEffect)
                : typeof(TriageProtocol1StatusEffect);

            StatusEffect.ApplyStatusEffect(activator, target, statusEffect, durationSeconds);
        }

        /// <summary>
        /// Bolster Resolve rider: Field Steward recovery commands (Rousing Shout, Cleanse Order)
        /// also grant party members within Leadership range (5m base) of the leader temporary HP,
        /// and, at rank 2, damage reduction. The temporary HP is applied unconditionally to every
        /// recipient; the damage-reduction status effect participates in the Leadership
        /// take-the-max damage-reduction family via <see cref="ILeadershipDamageReductionStatusEffect"/>.
        /// </summary>
        /// <returns>The allies Bolster Resolve was applied to.</returns>
        public static List<uint> ApplyBolsterResolve(uint activator, float durationSeconds)
        {
            var bolstered = new List<uint>();
            var rank = Stat.GetStatAdjustment(activator, StatType.LeadershipFieldStewardBolsterResolveRank);
            if (rank <= 0)
                return bolstered;

            var radius = GetLeadershipCommandRadius(activator);
            var shield = rank >= 2
                ? AbilityEffectScaling.ScaleHealBySourceSocial(activator, new HealAmount(54, 3f), new HealAmount(68, 3.75f))
                : AbilityEffectScaling.ScaleHealBySourceSocial(activator, new HealAmount(18, 2f), new HealAmount(23, 2.5f));

            foreach (var friendly in AbilityTargeting.GetFriendlyTargets(activator, activator, true, radius))
            {
                TemporaryHitPointEffects.ApplyFlat(
                    friendly,
                    "BOLSTER_RESOLVE",
                    shield.ForMaxHitPoints(GetMaxHitPoints(friendly)),
                    durationSeconds);

                if (rank >= 2)
                {
                    StatusEffect.ApplyStatusEffect(activator, friendly, typeof(BolsterResolve2StatusEffect), durationSeconds);
                }

                bolstered.Add(friendly);
            }

            return bolstered;
        }

        private static bool ToggleLeadershipAura(uint activator, StatType auraLevelStatType, Type[] statusEffectTypes)
        {
            var auraLevel = Stat.GetStatAdjustment(activator, auraLevelStatType);
            if (auraLevel <= 0 || statusEffectTypes.Length <= 0)
                return false;

            var statusEffectType = statusEffectTypes[Math.Clamp(auraLevel, 1, statusEffectTypes.Length) - 1];

            if (!Ability.ToggleAura(activator, statusEffectType))
                return false;

            foreach (var auraType in statusEffectTypes)
            {
                if (auraType != statusEffectType && Ability.RemoveAura(activator, auraType))
                    ToggleDeactivationNotice.SendAura(activator, auraType, statusEffectType);
            }

            Ability.ApplyAura(activator, statusEffectType, true, true, false,
                Ability.GetSuccessfulImpactVisualEffect(activator));
            return true;
        }
    }
}
