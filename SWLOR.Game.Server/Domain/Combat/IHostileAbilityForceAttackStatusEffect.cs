namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>The Force Attack a hostile ability's status effect carries, read when abilities of the same kind stack.</summary>
    public interface IHostileAbilityForceAttackStatusEffect
    {
        int ForceAttack { get; }
    }
}
