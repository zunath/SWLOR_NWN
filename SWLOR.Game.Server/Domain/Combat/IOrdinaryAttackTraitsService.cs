namespace SWLOR.Game.Server.Domain.Combat;

/// <summary>
/// Stat-driven rewards for ordinary hostile weapon hits across all weapon skills. The target change and the reconcile are the
/// <see cref="IAttackTargetTraits"/> port's.
/// </summary>
public interface IOrdinaryAttackTraitsService : IAttackTargetTraits
{
    void RecordHit(uint actor, uint target, long rollId);

    void Clear(uint actor);

    void ClearOnDeath(uint actor);

    void ClearActor(uint actor);

    /// <summary>A destroyed actor's object ID may be reused; drop its state without touching the object.</summary>
    void ForgetDestroyed(uint actor);
}
