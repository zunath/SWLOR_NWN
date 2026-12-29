using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Resolves which tint map materials a creature, a worn item or an item lying in an area shows, from the models it renders. Static
    /// code reaches the container's instance through <c>GameServices.TintMapModelResolver</c>.
    /// </summary>
    public interface ITintMapModelResolverService
    {
        /// <summary>The materials of every model the creature and its worn items render.</summary>
        IReadOnlyList<TintMapMaterialSelection> GetCurrentSelections(uint creature);

        /// <summary>The materials of an item lying in an area.</summary>
        IReadOnlyList<TintMapMaterialSelection> GetWorldItemSelections(uint item);

        /// <summary>The model resref of the robe on the creature's body, or empty when the creature has no modular body.</summary>
        string GetCurrentRobeModelResref(uint creature, int robeId);

        /// <summary>Copies the part's tint overrides from the source part's materials to the destination part's.</summary>
        void CopyArmorPartTintOverrides(uint creature, uint item, AppearanceArmor sourcePart, AppearanceArmor destinationPart);
    }
}
