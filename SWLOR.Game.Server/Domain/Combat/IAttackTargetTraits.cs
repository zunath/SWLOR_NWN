namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// A weapon trait tracker that follows the attacker's current target: the paired ranged traits and the ordinary attack traits.
    /// Both implement it; the attack action and the ready attack take every registration (in the order the paired ranged traits,
    /// then the ordinary attack traits) instead of the two services, which keeps each within its service limit.
    /// </summary>
    public interface IAttackTargetTraits
    {
        /// <summary>Records the attacker's current target; a change of target resets what the tracker counts against the old one.</summary>
        void RecordTargetChange(uint actor, uint target);

        /// <summary>Brings the tracker's state in line with the attacker's current equipment and status.</summary>
        void Reconcile(uint actor);
    }
}
