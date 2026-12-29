using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions;

/// <summary>Test-only reaction that knocks down whoever damages its owner, before the attacker's impact is over.</summary>
public sealed class KnockdownReactionProbeStatusEffect : StatusEffectBase
{
    public override string Name => "Knockdown reaction probe";
    public override EffectIconType Icon => EffectIconType.Invalid;
    public override bool PersistsOnLogout => false;
    public override bool SendsApplicationMessage => false;
    public override bool SendsWornOffMessage => false;

    protected override void OnDamageTaken(uint defender, uint attacker, int damage,
        CombatDamageType damageType, CombatDamageDeliveryType deliveryType) =>
        StatusEffect.ApplyStatusEffect(defender, attacker, typeof(KnockdownStatusEffect), 30f);
}
