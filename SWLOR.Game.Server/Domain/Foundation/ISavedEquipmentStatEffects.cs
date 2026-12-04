using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Foundation;

/// <summary>
/// Foundation's port for the stat rules a saved character's record effects need: an equipped item's stats counted on
/// the character's record. The game's stat services live above Foundation, so a content class answers it
/// (<c>SavedEquipmentStatEffects</c>) and <see cref="ISavedCharacterDataService"/> calls it.
/// </summary>
public interface ISavedEquipmentStatEffects
{
    /// <summary>Applies one property amount of an equipped item to the character's record, as <c>EquipmentStats</c> does live.</summary>
    void Apply(SavedCharacter character, SavedItem item, ItemPropertyType type, int subtype, int amount, bool isAdding);
}
