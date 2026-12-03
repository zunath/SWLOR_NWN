namespace SWLOR.Game.Server.Domain.Crafting;

/// <summary>
/// The tiers, levels and counts that a creature's Gathering, Engineering and Fabrication ranks unlock. The rank tables, the
/// constants and the members that take a rank rather than a creature stay static on <see cref="CraftRankMilestonesService"/>.
/// Static callers reach the container's instance of this interface through <c>GameServices.CraftRankMilestones</c>.
/// </summary>
public interface ICraftRankMilestonesService
{
    /// <summary>The harvester tier (1 to 5) the creature's Gathering rank allows.</summary>
    int GetHarvesterTier(uint creature);

    /// <summary>The refining tier (1 to 5) the creature's Gathering rank allows.</summary>
    int GetRefiningTier(uint creature);

    /// <summary>The items a power core refines beyond its base of three, for the creature's Gathering rank.</summary>
    int GetRefineryManagementLevel(uint creature);

    /// <summary>The scavenge site tier (1 to 5) the creature's Gathering rank allows.</summary>
    int GetScavengingTier(uint creature);

    /// <summary>The Hard Look level the creature's Gathering rank grants, which sets Quick Search's chance of a second search.</summary>
    int GetHardLookLevel(uint creature);

    /// <summary>The searches the creature's Gathering rank gets on a scavenge site's board.</summary>
    int GetSearches(uint creature);

    /// <summary>The spots of a scavenge site's board that are promising at the creature's Gathering rank.</summary>
    int GetPromisingSpots(uint creature);

    /// <summary>The chance, in percent, that a Search of promising ground finds something at the creature's Gathering rank.</summary>
    int GetPromisingChance(uint creature);

    /// <summary>The droid assembly tier (1 to 5) the creature's Engineering rank allows.</summary>
    int GetDroidAssemblyTier(uint creature);

    /// <summary>The highest recipe tier the creature's Fabrication rank can research.</summary>
    int GetResearchTier(uint creature);

    /// <summary>The research jobs the creature may run at once.</summary>
    int GetMaxConcurrentResearchJobs(uint creature);

    /// <summary>The licensed runs the creature's Fabrication rank adds to new blueprints.</summary>
    int GetBlueprintLicensedRunBonus(uint creature);
}
