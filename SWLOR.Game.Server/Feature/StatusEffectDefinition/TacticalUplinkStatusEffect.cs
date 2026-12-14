using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    /// <summary>
    /// Icon anchor only: Tactical Uplink no longer buffs allies (its hits now inflict
    /// <see cref="UplinkedStatusEffect"/>), and nothing applies this effect. The class stays because
    /// <see cref="OverwatchStatusEffect"/> shows its icon, and an icon keeps its anchor class.
    /// </summary>
    public sealed class TacticalUplinkStatusEffect : StatusEffectBase
    {
        public override string Name => "Tactical Uplink";
        public override EffectIconType Icon => EffectIconType.TacticalUplinkStatusEffect;
        public override StatusEffectCategory Categories => StatusEffectCategory.Buff;
        public override bool PersistsOnLogout => false;
    }
}
