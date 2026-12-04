namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// Who resumes a creature's attack after a cast ends or is interrupted. The activation steps part owns the interface and
    /// calls the registered listener; the Creatures attack resume part implements it and registers itself from a boot
    /// handler, so the steps part names no Creatures type (the companion control loop of the UsePerkFeat split map).
    /// </summary>
    public interface IAbilityAttackResumeListener
    {
        void ResumeAttack(uint activator, uint target, bool clearActions = true);
    }
}
