using System.Collections.Generic;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.UI.Component;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The armor parts a modular body can show and the repair of armor that names one it cannot. The model resolution and the repair
    /// planning stay static on <see cref="ArmorPartAppearanceService"/>. Static code reaches the container's instance through
    /// <c>GameServices.ArmorPartAppearance</c>.
    /// </summary>
    public interface IArmorPartAppearanceService
    {
        /// <summary>Replaces the worn armor's parts that have no model for the wearer's body; true when any changed.</summary>
        bool RemoveUnavailableParts(uint creature, uint item);

        /// <summary>The options of a part the wearer's body can show.</summary>
        GuiBindingList<GuiComboEntry> GetAvailableOptions(uint creature, AppearanceArmor part, IEnumerable<GuiComboEntry> options);
    }
}
