using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.AbilityDefinition.HeavyVibroblade
{
    /// <summary>
    /// The hit point cost of the Heavy Vibroblade abilities that spend their user's HP: the Might-scaled percent, the check that
    /// refuses the ability at 1 HP, and the payment, which temporary HP absorbs first and which never takes the user below 1 HP.
    /// </summary>
    public class HeavyVibrobladeHitPointCost
    {
        private ICombatRecorderService CombatRecorder { get; }
        private ICombatDamageTakenEffectsService CombatDamageTakenEffects { get; }
        private ICombatAbilityCostEffectsService CombatAbilityCostEffects { get; }

        public HeavyVibrobladeHitPointCost(ICombatRecorderService combatRecorder, ICombatDamageTakenEffectsService combatDamageTakenEffects, ICombatAbilityCostEffectsService combatAbilityCostEffects)
        {
            CombatRecorder = combatRecorder;
            CombatDamageTakenEffects = combatDamageTakenEffects;
            CombatAbilityCostEffects = combatAbilityCostEffects;
        }

        public void SacrificeHitPoints(uint activator, int percent)
        {
            SacrificeHitPoints(activator, percent, percent);
        }

        public void SacrificeHitPoints(uint activator, int basePercent, int minimumPercent)
        {
            var percent = GetHitPointCostPercent(activator, basePercent, minimumPercent);
            var cost = GameMath.PercentOf(GetMaxHitPoints(activator), percent);
            // Paid as the activator's own action so the combat log shows it, and measured when it lands.
            AssignCommand(activator, () => PayHitPoints(activator, cost));
        }

        private void PayHitPoints(uint activator, int cost)
        {
            // The payment stops at 1 HP. Temporary HP absorbs it first, so riders such as Bloodlust
            // scale with the HP actually lost.
            var payment = Math.Min(GetCurrentHitPoints(activator) - 1, cost);
            if (payment <= 0)
                return;

            var hitPointsSpent = CombatRules.CalculateHitPointsSpentThroughTemporaryHitPoints(
                payment,
                TemporaryHitPointEffectsService.GetRemaining(activator));
            if (CombatRecorder.IsRecording)
                CombatRecorder.ExpectHitPointCost(activator, payment);
            ApplyEffectToObject(DurationType.Instant, EffectDamage(payment), activator);
            CombatDamageTakenEffects.ApplyLowHPDamageTakenEffects(activator, payment);
            CombatAbilityCostEffects.ApplyHitPointSpendAbilityEffects(activator, hitPointsSpent, cost);
        }

        /// <summary>HP-cost abilities can't be used at 1 HP, where there is nothing left to pay.</summary>
        public static string ValidateCanSpendHitPoints(uint activator)
        {
            return GetCurrentHitPoints(activator) > 1
                ? string.Empty
                : "You need more than 1 HP to use this ability.";
        }

        public static int GetHitPointCostPercent(uint activator, int basePercent, int minimumPercent)
        {
            return CalculateHitPointCostPercent(basePercent, minimumPercent,
                GetAbilityScore(activator, AbilityType.Might));
        }

        public static int CalculateHitPointCostPercent(int basePercent, int minimumPercent, int might)
        {
            return HeavyVibrobladeMightCostRules.Percent(basePercent, minimumPercent, might);
        }
    }
}
