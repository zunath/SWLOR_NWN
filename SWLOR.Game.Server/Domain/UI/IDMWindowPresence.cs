using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.UI
{
    /// <summary>
    /// The DM presence reads the window service makes: whether a DM controls a player, and where DM windows are shown. UI owns
    /// the interface and the DM presence's control part (<c>IDMPresenceControlService</c>) extends it (supply rule 2 of
    /// MaintainabilityRefactorDomainOrder.md).
    /// </summary>
    public interface IDMWindowPresence
    {
        /// <summary>
        /// Returns true when an object from GetFirstPC/GetNextPC belongs to a DM. GetFirstPC keeps returning a DM's
        /// avatar while they possess a creature, and GetIsDM, GetIsDMPossessed, and GetIsPC are all false for the
        /// avatar then, so the creature the player controls is checked too.
        /// </summary>
        /// <param name="player">An object returned by GetFirstPC or GetNextPC.</param>
        bool IsControlledByDM(uint player);

        /// <summary>
        /// Returns every valid object a window can be shown on for whoever is acting: the actor itself and, for a DM,
        /// the DM avatar and the creature the window was last opened on through <c>IDMPresenceService.ToggleWindow</c>.
        /// </summary>
        /// <param name="actor">A player, a DM avatar, or the creature a DM possesses.</param>
        /// <param name="type">The window.</param>
        IEnumerable<uint> GetShownOn(uint actor, GuiWindowType type);
    }
}
