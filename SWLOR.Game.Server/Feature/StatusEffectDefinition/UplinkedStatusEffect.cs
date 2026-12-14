using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    /// <summary>
    /// Tactical Uplink's mark: an enemy hit by an Assault Gadget takes more fire, electrical, and ice damage.
    /// </summary>
    public sealed class UplinkedStatusEffect : StatusEffectBase
    {
        public const float DurationSeconds = 12f;
        public const int ElementalResistancePenalty = 10;

        public override string Name => "Uplinked";
        public override EffectIconType Icon => EffectIconType.UplinkedStatusEffect;
        public override StatusEffectCategory Categories => StatusEffectCategory.Debuff;
        public override bool PersistsOnLogout => false;

        public UplinkedStatusEffect()
        {
            StatGroup.Resists[ResistanceType.Fire] = -ElementalResistancePenalty;
            StatGroup.Resists[ResistanceType.Electrical] = -ElementalResistancePenalty;
            StatGroup.Resists[ResistanceType.Ice] = -ElementalResistancePenalty;
        }
    }
}
