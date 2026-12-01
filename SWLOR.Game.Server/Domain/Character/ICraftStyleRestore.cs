namespace SWLOR.Game.Server.Domain.Character;

/// <summary>
/// Applying the crafting styles a player selected again. Character owns it so the ghost restore after a revive can ask for the
/// styles without naming Crafting; <c>ICraftStyleEffectsService</c> extends it, so <c>GameServices.CraftStyleEffects.Restore</c>
/// binds here.
/// </summary>
public interface ICraftStyleRestore
{
    /// <summary>
    /// Makes the player's style effects match the record: each selected style whose perk is still owned is applied, and any other
    /// style effect is removed. A dead player is left alone until they revive.
    /// </summary>
    void Restore(uint creature);
}
