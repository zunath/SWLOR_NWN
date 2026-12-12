using SWLOR.Game.Server.Service.StatusEffectService;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    public sealed class SaturationStrikeFragmentationStatusEffect : FragmentationStatusEffect
    {
        public const int DurationSeconds = 30;
        public override string Name => "Saturation Strike Fragmentation";
        public override bool PreservesTickScheduleOnRefresh => true;

        public SaturationStrikeFragmentationStatusEffect() : base(8, 6f) { }

        public override IStatusEffect Clone() => new SaturationStrikeFragmentationStatusEffect();
    }
}
