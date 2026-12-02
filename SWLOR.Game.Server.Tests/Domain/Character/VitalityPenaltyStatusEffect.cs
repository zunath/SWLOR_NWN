using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>A status effect that moves a creature's Vitality by a fixed amount.</summary>
internal sealed class VitalityPenaltyStatusEffect : StatusEffectBase
{
    // The status effect catalog creates every effect type it finds without arguments.
    public VitalityPenaltyStatusEffect()
    {
    }

    public VitalityPenaltyStatusEffect(int vitality)
    {
        StatGroup.Abilities[AbilityType.Vitality] = vitality;
    }

    public override string Name => "Vitality Probe";
    public override EffectIconType Icon => default;
}
