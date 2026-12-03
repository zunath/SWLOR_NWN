using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Gathering;

namespace SWLOR.Game.Server.Domain.Crafting;

/// <summary>
/// The gatherer's Gathering styles that need the player record, the perks and the status effects: which they own, which is active and how the
/// window switches between them. The style tables, names and descriptions stay static on <see cref="GatheringStylesService"/>. Static
/// callers reach the container's instance of this interface through <c>GameServices.GatheringStyles</c>.
/// </summary>
public interface IGatheringStylesService
{
    /// <summary>True when the player owns the perk of <paramref name="style"/>; <see cref="GatheringStyle.None"/> is never owned.</summary>
    bool IsOwned(uint player, GatheringStyle style);

    /// <summary>The styles the player has bought.</summary>
    IReadOnlyList<GatheringStyle> Owned(uint player);

    /// <summary>The active style, or <see cref="GatheringStyle.None"/>.</summary>
    GatheringStyle Active(uint player);

    /// <summary>
    /// Makes <paramref name="style"/> the only active style and records it as the gatherer's selection. A style the player does not own,
    /// or <see cref="GatheringStyle.None"/>, clears them all.
    /// </summary>
    void Select(uint player, GatheringStyle style);

    /// <summary>Removes an active style the player no longer owns, such as after refunding its perk, and forgets it as their selection.</summary>
    void RemoveUnowned(uint player);
}
