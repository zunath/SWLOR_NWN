using System;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.NWScript.Enum;
using static SWLOR.Game.Server.Composition.GameServices;
using SWLOR.Game.Server.Composition;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    /// <summary>Visible marker for a target whose Suppression is reducing outgoing damage.</summary>
    [StatConfiguredIcon]
    public sealed class ContainmentNetStatusEffect : StatusEffectBase, IStatusEffectRemovedHandler, IRemoveWhenSourceExits
    {
        public const int MaximumDamagePenaltyPercent = ContainmentNetRules.MaximumDamagePenaltyPercent;

        public override string Name => "Containment Net";
        public override EffectIconType Icon => EffectIconType.SuppressionStatusEffect;
        public override StatusEffectCategory Categories => StatusEffectCategory.Debuff;
        public override StatusEffectStackType StackingType => StatusEffectStackType.StackFromMultipleSources;
        public override bool PersistsOnLogout => false;
        public override bool SendsApplicationMessage => false;

        public int DamageAdjustmentPercent { get; }

        public ContainmentNetStatusEffect()
            : this(-10)
        {
        }

        public ContainmentNetStatusEffect(int damageAdjustmentPercent)
        {
            DamageAdjustmentPercent = damageAdjustmentPercent;
            StatGroup.Stats[StatType.DamageDealtPercentAdjustment] = damageAdjustmentPercent;
        }

        public override float Frequency => 1f;

        protected override void Tick(uint creature)
        {
            if (!GetIsObjectValid(Source))
            {
                IsFlaggedForRemoval = true;
                return;
            }

            var requiredStacks = Stat.GetStatAdjustment(Source, StatType.SuppressionStackDamageDealtRequiredStacks);
            var adjustment = Stat.GetStatAdjustment(Source, StatType.SuppressionStackDamageDealtPercentAdjustment);
            if (!ContainmentNetRules.ShouldRemainActive(
                    GameServices.CombatSuppression.GetSuppressionStackCount(creature, Source),
                    requiredStacks,
                    adjustment))
            {
                IsFlaggedForRemoval = true;
            }
        }

        // Forwards to the rules the suppression logic reads; the consumers that still name this class move off it with their own change.
        public static bool ShouldRemainActive(int stackCount, int requiredStacks, int damageAdjustment)
        {
            return ContainmentNetRules.ShouldRemainActive(stackCount, requiredStacks, damageAdjustment);
        }

        public void AfterRemoved(uint creature)
        {
            GameServices.CombatSuppression.ReconcileContainmentNetStatuses(creature);
        }

        public static int GetCappedDamageAdjustment(int adjustment, int remainingPenaltyPercent)
        {
            return ContainmentNetRules.GetCappedDamageAdjustment(adjustment, remainingPenaltyPercent);
        }

        public override IStatusEffect Clone() => new ContainmentNetStatusEffect(DamageAdjustmentPercent);
    }
}
