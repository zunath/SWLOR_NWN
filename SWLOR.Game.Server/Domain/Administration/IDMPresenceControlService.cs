using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.UI;

namespace SWLOR.Game.Server.Domain.Administration
{
    /// <summary>
    /// Who a DM acts through and where the DM windows are shown: the reads the window service makes of the DM presence
    /// (<see cref="IDMWindowPresence"/>) and the window targets the presence records. A part of the DM presence with no
    /// service, so the window service and the DM object search read it without reaching the presence's windows.
    /// </summary>
    public interface IDMPresenceControlService : IDMWindowPresence
    {
        /// <summary>
        /// Returns the DM avatar behind a creature a DM possesses, or the object itself.
        /// DM windows opened while possessing a creature belong to that creature's view.
        /// </summary>
        /// <param name="actor">A DM avatar or the creature they possess.</param>
        uint GetDM(uint actor);

        /// <summary>
        /// Returns the creature a DM is acting through: the creature they possess, or their avatar. Anything else,
        /// including any player from GetFirstPC/GetNextPC, is returned unchanged, so messages, chat, and shader
        /// updates sent to the result reach a possessing DM.
        /// </summary>
        /// <param name="actor">A DM avatar, the creature they possess, or a player.</param>
        uint GetControlledCreature(uint actor);

        /// <summary>
        /// Returns the DM avatar, and the object a window was last opened on through <c>IDMPresenceService.ToggleWindow</c>.
        /// </summary>
        /// <param name="dm">The DM avatar.</param>
        /// <param name="type">The window.</param>
        IEnumerable<uint> GetWindowTargets(uint dm, GuiWindowType type);

        /// <summary>
        /// Records the object a DM window was last opened on, so it can be moved or closed from there later.
        /// </summary>
        /// <param name="dm">The DM avatar.</param>
        /// <param name="type">The window.</param>
        /// <param name="controlled">The creature the window was opened on.</param>
        void SetWindowTarget(uint dm, GuiWindowType type, uint controlled);
    }
}
