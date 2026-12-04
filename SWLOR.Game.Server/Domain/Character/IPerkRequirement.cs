namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// A requirement of a perk level. The rule keeps its values; the checks (met or not, the requirement text) are the
    /// checker's: <see cref="IPerkService.CheckRequirements(IPerkRequirement, uint)"/> and
    /// <see cref="IPerkService.GetRequirementText"/>.
    /// </summary>
    public interface IPerkRequirement
    {
        PerkRequirementCategory Category { get; }
    }

}
