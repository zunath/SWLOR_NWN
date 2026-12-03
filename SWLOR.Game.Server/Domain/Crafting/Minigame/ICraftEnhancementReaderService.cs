using SWLOR.Game.Server.Domain.Crafting.Minigame;

namespace SWLOR.Game.Server.Domain.Crafting;

/// <summary>
/// What an enhancement item gives a crafted item and what it costs the craft, as the crafting windows and the craft world read it.
/// Static callers reach the container's instance of this interface through <c>GameServices.CraftEnhancementReader</c>.
/// </summary>
public interface ICraftEnhancementReaderService
{
    /// <summary>Reads an enhancement item for a recipe. Properties made for another kind of item are ignored.</summary>
    CraftEnhancementReading Read(uint enhancement, RecipeDetail recipe);
}
