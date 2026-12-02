using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Replaces the engine's weapon damage roll. The damage rules are shared with the paired ranged shot and live in
/// <see cref="ICombatWeaponDamageRollService"/>; the engine function is never called.
/// </summary>
public sealed unsafe class GetDamageRollSink : IGetDamageRollSink
{
    private readonly ICombatWeaponDamageRollService _weaponDamageRoll;

    public GetDamageRollSink(ICombatWeaponDamageRollService weaponDamageRoll)
    {
        _weaponDamageRoll = weaponDamageRoll;
    }

    public int GetDamageRoll(void* thisPtr, void* pTarget, int bOffHand, int bCritical, int bSneakAttack, int bDeathAttack, int bForceMax)
        => _weaponDamageRoll.ResolveWeaponDamage(thisPtr, pTarget, bOffHand, bCritical, bSneakAttack, bDeathAttack, bForceMax);
}
