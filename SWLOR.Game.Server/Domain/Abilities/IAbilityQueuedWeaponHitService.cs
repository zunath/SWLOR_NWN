using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The hit of a queued weapon ability (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md).
    /// The off-hand cycle and the queued weapon ability part reach it through <see cref="IQueuedWeaponAbilityHitListener"/>; static
    /// callers reach the container's instance through <c>GameServices.AbilityQueuedWeaponHit</c>; its handlers are on
    /// <see cref="AbilityQueuedWeaponHitService"/>.
    /// </summary>
    public interface IAbilityQueuedWeaponHitService : IQueuedWeaponAbilityHitListener
    {
    }
}
