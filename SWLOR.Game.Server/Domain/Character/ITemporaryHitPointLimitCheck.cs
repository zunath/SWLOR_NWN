namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// The temporary hit point limit check the status effects ask for after an effect changes a creature's Vitality. The temporary hit
    /// point service implements it and registers itself with <see cref="IStatusEffectService.RegisterTemporaryHitPointLimitCheck"/> from
    /// a boot handler, because it reads the status effects and so cannot be taken through their constructor (supply rule 3 of
    /// MaintainabilityRefactorDomainOrder.md).
    /// </summary>
    public interface ITemporaryHitPointLimitCheck
    {
        /// <summary>
        /// Schedules the limit check after a change to maximum HP, such as an HP budget or a native Vitality effect. The check runs
        /// once the change has settled and never iterates effects synchronously, so it is safe inside effect removal callbacks.
        /// </summary>
        void ScheduleLimitCheck(uint target);
    }
}
