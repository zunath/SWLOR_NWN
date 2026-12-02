namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// What a weapon hit tells the Leadership combat point: the one call the paired ranged shot and the off-hand cycle make
    /// into Abilities. Combat owns this port so those parts never name a service above them; <c>IAbilityAuraService</c> extends
    /// it and the container hands out the aura service itself.
    /// </summary>
    public interface ILeadershipWeaponHitRecording
    {
        void RecordLeadershipWeaponHit(uint player, uint target);
    }
}
