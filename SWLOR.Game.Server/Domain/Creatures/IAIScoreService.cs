using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Creatures
{
    /// <summary>
    /// The score calculations of the AI actions that read enmity or status effects. Static callers reach the container's
    /// instance of this interface through <c>GameServices.AIScore</c>. The calculations that need no service stay static on
    /// <see cref="AIScoreService"/>.
    /// </summary>
    public interface IAIScoreService
    {
        /// <summary>
        /// Scores a self-buff using the same replacement relationships as status application.
        /// The ability supplies its effect definition; AI has no ability-specific rank markers.
        /// </summary>
        AIScoreCalculation SelfBuff<T>(int abilityLevel) where T : IStatusEffect, new();

        /// <summary>
        /// Scores a taunt. Taunting a target the creature already holds by a secure margin wastes
        /// resources that its other abilities need, so the taunt only scores when threat has slipped.
        /// </summary>
        AIScoreCalculation ThreatControl(int abilityLevel);

        /// <summary>
        /// Scores an area taunt by the number of nearby hostiles whose threat the creature does not
        /// already hold by a secure margin.
        /// </summary>
        AIScoreCalculation AreaThreatControl(int abilityLevel, float radius);

        /// <summary>The score of an ability: the one it declares, or the default for its kind, kept above the hit point cost reserve.</summary>
        AIScoreCalculation Ability(AbilityDetail ability);
    }
}
