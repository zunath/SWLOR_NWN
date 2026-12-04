namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Removes a creature's queued weapon ability and tells it and nearby players (part of the UsePerkFeat split).
    /// Companion control, the weapon queue's expiry timer and static callers reach it here.
    /// </summary>
    public interface ICombatWeaponAbilityDequeueService
    {
        /// <summary>Dequeues the creature's queued weapon ability, when <paramref name="expectedAbilityId"/> is given only that one.</summary>
        void DequeueWeaponAbility(uint target, bool sendMessage = true, string expectedAbilityId = null);
    }
}
