using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.Game.Server.Service.StatService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    public sealed class GuardingStepStatusEffect : StatusEffectBase
    {
        private readonly int _evasionPercentAdjustment;
        private readonly int _physicalDefensePercentAdjustment;

        public override string Name => "Guarding Step";
        public override EffectIconType Icon => EffectIconType.GuardingStepStatusEffect;

        public GuardingStepStatusEffect()
            : this(25, 20)
        {
        }

        public GuardingStepStatusEffect(
            int evasionPercentAdjustment,
            int physicalDefensePercentAdjustment)
        {
            _evasionPercentAdjustment = evasionPercentAdjustment;
            _physicalDefensePercentAdjustment = physicalDefensePercentAdjustment;

            StatGroup.Stats[StatType.PhysicalDefensePercentAdjustment] = _physicalDefensePercentAdjustment;
            StatGroup.Stats[StatType.EvasionPercentAdjustment] = _evasionPercentAdjustment;
        }

        public override IStatusEffect Clone()
        {
            return new GuardingStepStatusEffect(
                _evasionPercentAdjustment,
                _physicalDefensePercentAdjustment);
        }
    }
}
