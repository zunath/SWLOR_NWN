using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// How a player acquires the incubation field note a key item stands for. Items owns the interface and
    /// <c>IIncubationFieldNoteService</c> extends it (supply rule 2 of MaintainabilityRefactorDomainOrder.md), so the key item icons
    /// need nothing from the companion domain above them.
    /// </summary>
    public interface IKeyItemFieldNoteLookup
    {
        /// <summary>
        /// Looks up the field note a key item stands for.
        /// </summary>
        /// <param name="keyItem">The key item.</param>
        /// <param name="acquisition">How the note is acquired, when the key item is a registered field note.</param>
        /// <returns>True when the key item is a registered field note.</returns>
        bool TryGetFieldNoteAcquisition(KeyItemType keyItem, out KeyItemFieldNoteAcquisition acquisition);
    }
}
