using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The recurring and batched impacts of the ability split (<c>Readmes/MaintainabilityRefactorAbilitySplit.md</c>) over the
/// lifecycle's double, the bench's impact state store, recorder and delivery stand-ins, with its call into the hit riders
/// answered by the bench, as the lifecycle's double answered it before the move.
/// </summary>
public sealed class TestAbilityRepeatedImpactService : AbilityRepeatedImpactService
{
    private readonly AbilityBench _bench;

    public TestAbilityRepeatedImpactService(
        AbilityBench bench,
        IAbilityImpactLifecycleService lifecycle,
        IAbilityImpactState impactState,
        ICombatRecorderService combatRecorder,
        IAbilityDamageDeliveryService damageDelivery)
        : base(lifecycle, impactState, combatRecorder, damageDelivery, FacadeForwarder.For<ICombatAbilityHitRidersService>())
    {
        _bench = bench;
    }

    // The telegraphed impact answers the same through its own (TestAbilityService).
    protected override void ApplyAbilityImpactEffects(uint activator, AbilityImpactSummary summary) =>
        _bench.Log.Add($"ApplyAbilityImpactEffects:{activator}:{summary.ImpactedTargetCount}");
}
