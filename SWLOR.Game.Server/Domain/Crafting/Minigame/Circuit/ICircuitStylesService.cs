using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Circuit;

namespace SWLOR.Game.Server.Domain.Crafting;

/// <summary>
/// The crafter's Circuit styles that need the player record, the perks and the status effects: which they own, which is active and how the
/// window switches between them. The style tables, names and descriptions stay static on <see cref="CircuitStylesService"/>. Static
/// callers reach the container's instance of this interface through <c>GameServices.CircuitStyles</c>.
/// </summary>
public interface ICircuitStylesService
{
    /// <summary>True when the player owns the perk of <paramref name="style"/>; <see cref="CircuitStyle.None"/> is never owned.</summary>
    bool IsOwned(uint player, CircuitStyle style);

    /// <summary>The styles the player has bought.</summary>
    IReadOnlyList<CircuitStyle> Owned(uint player);

    /// <summary>The active style, or <see cref="CircuitStyle.None"/>.</summary>
    CircuitStyle Active(uint player);

    /// <summary>
    /// Makes <paramref name="style"/> the only active style and records it as the crafter's selection. A style the player does not own,
    /// or <see cref="CircuitStyle.None"/>, clears them all.
    /// </summary>
    void Select(uint player, CircuitStyle style);

    /// <summary>Removes an active style the player no longer owns, such as after refunding its perk, and forgets it as their selection.</summary>
    void RemoveUnowned(uint player);
}
