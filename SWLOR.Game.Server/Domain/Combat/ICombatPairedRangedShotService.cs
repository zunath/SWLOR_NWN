using NWN.Native.API;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The companion pistol's shot of a paired ranged swing: rolls it as a ranged attack, then applies its damage when the bolt
    /// arrives. Moved from <c>Native/PairedRangedAttackCycle.ResolveCompanion</c> with <c>Native/ResolvedCombatDamage</c>.
    /// <see cref="ICombatOffHandCycleService"/> calls it when the companion's delay ends.
    /// </summary>
    public interface ICombatPairedRangedShotService
    {
        void ResolveCompanion(CNWSCreature creature, CNWSObject target, WeaponShotProfile profile);
    }
}
