using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    /// <summary>
    /// Embattled (Surrounded, Not Outmatched): each distinct hostile attacker currently pressuring the
    /// wearer grants one stack (up to a stat-defined maximum). Each stack grants flat Defense and Force Defense.
    /// Center of the Storm grants additional Mobility Resistance once the high-stack threshold is reached.
    /// The attackers, the refresh and the stack count live in <see cref="ICombatGuardTrackingService"/>.
    /// </summary>
    public sealed class EmbattledStatusEffect : StatusEffectBase, IEmbattledStatusEffect
    {
        private readonly int _stacks;
        private readonly int _defensePercent;
        private readonly int _forceDefensePercent;
        private readonly int _mobilityResistance;

        public int Stacks => _stacks;

        public override string Name => "Embattled";
        public override EffectIconType Icon => EffectIconType.EmbattledStatusEffect;
        public override StatusEffectCategory Categories => StatusEffectCategory.Buff;
        public override bool PersistsOnLogout => false;

        public EmbattledStatusEffect()
            : this(1, 2, 2, 0)
        {
        }

        public EmbattledStatusEffect(int stacks, int defensePercent, int forceDefensePercent, int mobilityResistance)
        {
            _stacks = stacks;
            _defensePercent = defensePercent;
            _forceDefensePercent = forceDefensePercent;
            _mobilityResistance = mobilityResistance;

            if (defensePercent != 0)
                StatGroup.Stats[StatType.PhysicalDefensePercentAdjustment] = defensePercent;
            if (forceDefensePercent != 0)
                StatGroup.Stats[StatType.ForceDefensePercentAdjustment] = forceDefensePercent;
            if (mobilityResistance != 0)
                StatGroup.Stats[StatType.MobilityResistance] = mobilityResistance;
        }

        public override IStatusEffect Clone()
        {
            return new EmbattledStatusEffect(_stacks, _defensePercent, _forceDefensePercent, _mobilityResistance);
        }

        // Compares the live stats, so a consumed stat is restored by a fresh application.
        bool IEmbattledStatusEffect.HasValues(int stacks, int defense, int forceDefense, int mobility)
        {
            return _stacks == stacks &&
                   StatGroup.Stats.GetValueOrDefault(StatType.PhysicalDefensePercentAdjustment) == defense &&
                   StatGroup.Stats.GetValueOrDefault(StatType.ForceDefensePercentAdjustment) == forceDefense &&
                   StatGroup.Stats.GetValueOrDefault(StatType.MobilityResistance) == mobility;
        }
    }
}
