using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The late damage stages of the ability split (<c>Readmes/MaintainabilityRefactorAbilitySplit.md</c>) over the bench's impact
/// state store, magnitude part and resistance stand-in, with its calls into the combat services answered by the bench, as the
/// damage inputs' and damage stages' doubles answered them before the move (the same log entries, the same values).
/// </summary>
public sealed class TestAbilityIncomingDamageService : AbilityIncomingDamageService
{
    private readonly AbilityBench _bench;

    public TestAbilityIncomingDamageService(AbilityBench bench, IAbilityImpactState impactState, ICombatAbilityMagnitudeService magnitude, IResistanceService resistance)
        : base(impactState, FacadeForwarder.For<ICombatDamageModifiersService>(), magnitude, FacadeForwarder.For<ICombatDamageReflectionService>(),
            FacadeForwarder.For<ICombatDamageTakenService>(), resistance)
    {
        _bench = bench;
    }

    private void Log(string entry) => _bench.Log.Add(entry);

    // The damage stages part answers its own damage-dealt stage the same way (TestAbilityDamageStageService).
    protected override int ApplyDamageDealtModifiers(uint attacker, uint defender, int damage, SkillType skillType, CombatDamageType damageType, bool isAbilityDamage, bool canApplyRandomFlatBonuses, bool isLandedAttack, AbilityDetail ability, out int targetStatusDamagePercentAdjustment, int abilityDamagePercentAdjustment, int lowHPAbilityDamagePercentAdjustment)
    {
        Log($"DealtModifiers:{damage}:{abilityDamagePercentAdjustment}:{lowHPAbilityDamagePercentAdjustment}");
        targetStatusDamagePercentAdjustment = 0;
        return damage;
    }

    protected override int ApplyIncomingPhysicalToForceConversion(uint attacker, uint defender, CombatDamageType damageType, ref int physicalDamage, int targetStatusDamagePercentAdjustment)
    {
        Log($"ForceConversion:{physicalDamage}");
        return 0;
    }

    protected override int ApplyTypedLeadershipDamageTakenModifier(uint defender, int damage, CombatDamageType damageType)
    {
        Log($"TypedLeadership:{damage}");
        return damage;
    }

    protected override int ApplyDamageTakenModifiers(uint defender, int damage, uint attacker, CombatDamageType damageType, int targetStatusDamagePercentAdjustment, bool typedLeadershipReductionAlreadyApplied)
    {
        Log($"TakenModifiers:{damage}:{typedLeadershipReductionAlreadyApplied}");
        return damage * _bench.IncomingDamageTakenPercent / 100;
    }
}
