using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Forge;

namespace SWLOR.Game.Server.Domain.Crafting;

/// <summary>
/// The crafter's Plasma Forge styles that need the player record, the perks and the status effects: which they own, which is active and how the
/// window switches between them. The style tables, names and descriptions stay static on <see cref="ForgeStylesService"/>. Static
/// callers reach the container's instance of this interface through <c>GameServices.ForgeStyles</c>.
/// </summary>
public interface IForgeStylesService
{
    /// <summary>True when the player owns the perk of <paramref name="style"/>; <see cref="ForgeStyle.None"/> is never owned.</summary>
    bool IsOwned(uint player, ForgeStyle style);

    /// <summary>The styles the player has bought.</summary>
    IReadOnlyList<ForgeStyle> Owned(uint player);

    /// <summary>The active style, or <see cref="ForgeStyle.None"/>.</summary>
    ForgeStyle Active(uint player);

    /// <summary>
    /// Makes <paramref name="style"/> the only active style and records it as the crafter's selection. A style the player does not own,
    /// or <see cref="ForgeStyle.None"/>, clears them all.
    /// </summary>
    void Select(uint player, ForgeStyle style);

    /// <summary>Removes an active style the player no longer owns, such as after refunding its perk, and forgets it as their selection.</summary>
    void RemoveUnowned(uint player);

    /// <summary>
    /// Applies the style the crafter selected again (every crafting skill's, as <see cref="ICraftStyleEffectsService.Restore"/> does), after a
    /// death, a login or a trip to space may have cost the crafter its effect. The Plasma Forge window reads it here so that it holds one
    /// service fewer (P5-12f1, D9).
    /// </summary>
    void Restore(uint player);
}
