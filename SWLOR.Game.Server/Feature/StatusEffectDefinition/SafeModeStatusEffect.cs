using SWLOR.Game.Server.Domain.Crafting.Minigame.Circuit;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.Game.Server.Domain.Crafting;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    /// <summary>The Engineering Circuit style Safe Mode. The craft window applies it when the crafter picks the style.</summary>
    public sealed class SafeModeStatusEffect : StatusEffectBase
    {
        public override string Name => "Safe Mode";
        public override StatusEffectActivationType ActivationType => StatusEffectActivationType.Passive;
        public override StatusEffectSourceType SourceType => StatusEffectSourceType.CraftingStyle;
        public override EffectIconType Icon => EffectIconType.SafeModeStatusEffect;
        public override StatusEffectCategory Categories => StatusEffectCategory.Buff;
        public override bool PersistsOnLogout => false;
        public override bool SendsApplicationMessage => false;
        public override bool SendsWornOffMessage => false;

        public SafeModeStatusEffect()
        {
            foreach (var (stat, value) in CircuitStylesService.StatsOf(CircuitStyle.SafeMode))
                StatGroup.Stats[stat] = value;
        }
    }
}
