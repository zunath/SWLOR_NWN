using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.NWScript.Enum;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    public sealed class EmergencySealant1StatusEffect : StatusEffectBase
    {
        public override string Name => "Emergency Sealant";
        public override EffectIconType Icon => EffectIconType.EmergencySealant1StatusEffect;
        public override StatusEffectCategory Categories => StatusEffectCategory.Buff;
        public override float Frequency => 3f;
        public override bool PersistsOnLogout => false;

        private static readonly HealAmount HealPerTick = new(5, 0.25f);

        protected override void Tick(uint creature)
        {
            AbilityEffectScaling.ApplyScaledHeal(Source, creature, HealPerTick);
        }
    }
}
