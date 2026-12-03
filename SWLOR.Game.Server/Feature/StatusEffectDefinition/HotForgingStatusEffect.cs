using SWLOR.Game.Server.Domain.Crafting.Minigame.Forge;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.Game.Server.Domain.Crafting;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    /// <summary>The Smithery Plasma Forge style Hot Forging. The Plasma Forge window applies it when the crafter picks the style.</summary>
    public sealed class HotForgingStatusEffect : StatusEffectBase
    {
        public override string Name => "Hot Forging";
        public override StatusEffectActivationType ActivationType => StatusEffectActivationType.Passive;
        public override StatusEffectSourceType SourceType => StatusEffectSourceType.CraftingStyle;
        public override EffectIconType Icon => EffectIconType.HotForgingStatusEffect;
        public override StatusEffectCategory Categories => StatusEffectCategory.Buff;
        public override bool PersistsOnLogout => false;
        public override bool SendsApplicationMessage => false;
        public override bool SendsWornOffMessage => false;

        public HotForgingStatusEffect()
        {
            foreach (var (stat, value) in ForgeStylesService.StatsOf(ForgeStyle.HotForging))
                StatGroup.Stats[stat] = value;
        }
    }
}
