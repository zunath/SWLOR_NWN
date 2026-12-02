using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Replaces the engine's attack roll. The roll rules are shared with the paired ranged shot and live in
/// <see cref="ICombatAttackRollService"/>; the engine function is never called.
/// </summary>
public sealed unsafe class ResolveAttackRollSink : IResolveAttackRollSink
{
    private readonly ICombatAttackRollService _attackRoll;

    public ResolveAttackRollSink(ICombatAttackRollService attackRoll)
    {
        _attackRoll = attackRoll;
    }

    public void ResolveAttackRoll(void* thisPtr, void* pTarget)
        => _attackRoll.ResolveWeaponRoll(thisPtr, pTarget);
}
