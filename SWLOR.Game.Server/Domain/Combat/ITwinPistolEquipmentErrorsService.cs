namespace SWLOR.Game.Server.Domain.Combat;

/// <summary>
/// The refusal a creature's current hands earn for an attack or an ability. Static callers reach the container's instance through
/// <c>GameServices.TwinPistolEquipmentErrors</c>.
/// </summary>
public interface ITwinPistolEquipmentErrorsService
{
    /// <summary>
    /// The message for a Twin Pistol main hand without its generated off-hand pistol, or for an unusable weapon the pair could not
    /// return to the inventory; an empty string when the hands can attack. A failed return that no longer applies is cleared.
    /// </summary>
    string GetUnusableEquipmentError(uint creature);
}
