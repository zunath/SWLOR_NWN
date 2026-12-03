using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Crafting;

/// <summary>
/// The base XP of a craft, which reads the recipe's XP and the minigame route of its skill. The multipliers, the pace constants and the
/// scaling stay static on <see cref="CraftMinigameXpService"/>. Static callers reach the container's instance of this interface through
/// <c>GameServices.CraftMinigameXp</c>.
/// </summary>
public interface ICraftMinigameXpService
{
    /// <summary>
    /// The XP a craft of the recipe is worth before bonuses: <c>Craft.GetBaseRecipeXP</c> times the multiplier of the minigame that
    /// crafts the recipe's skill, at the recipe's level, times the crafting pace multiplier of the recipe's skill.
    /// </summary>
    int BaseXp(RecipeDetail recipe, int skillRank);
}
