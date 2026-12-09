namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// The one question the equip check asks about crafting windows. Items owns the interface and
    /// <c>ICraftMinigameRoutingService</c> extends it, so <see cref="ItemEquipService"/> reads it without naming the Crafting service.
    /// </summary>
    public interface ICraftWindowQuery
    {
        /// <summary>True when the player has any crafting minigame window open, or the research Experiment.</summary>
        bool IsAnyCraftWindowOpen(uint player);
    }
}
