using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    [StatConfiguredIcon]
    public sealed class MeleeRepeatedTargetDamageStatusEffect : StatusEffectBase
    {
        public int Stacks { get; }

        public override string Name => "Melee Repeated Target Damage";
        public override EffectIconType Icon { get; }
        public override StatusEffectCategory Categories => StatusEffectCategory.Buff;
        public override bool PersistsOnLogout => false;
        public override bool SendsApplicationMessage => false;
        public override bool SendsWornOffMessage => false;

        public MeleeRepeatedTargetDamageStatusEffect()
            : this(1, EffectIconType.Invalid)
        {
        }

        public MeleeRepeatedTargetDamageStatusEffect(int stacks, EffectIconType icon)
        {
            Stacks = stacks;
            Icon = icon;
        }

        public override IStatusEffect Clone()
        {
            return new MeleeRepeatedTargetDamageStatusEffect(Stacks, Icon);
        }
    }
}
