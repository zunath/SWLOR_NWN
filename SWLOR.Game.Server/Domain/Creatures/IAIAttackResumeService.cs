using SWLOR.Game.Server.Domain.Abilities;

namespace SWLOR.Game.Server.Domain.Creatures
{
    /// <summary>
    /// Resumes a creature's attack after a cast ends or is interrupted (part of the UsePerkFeat split). Not reached by name from
    /// Abilities: the instance registers itself with the activation steps as their <see cref="IAbilityAttackResumeListener"/>.
    /// Static callers reach the container's instance through <c>GameServices.AIAttackResume</c>.
    /// </summary>
    public interface IAIAttackResumeService : IAbilityAttackResumeListener
    {
    }
}
