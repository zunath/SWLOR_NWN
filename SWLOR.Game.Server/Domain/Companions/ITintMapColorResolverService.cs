using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The saved and effective colour of a material layer, which read the model's material table. The colour reads that need no table
    /// (the standard colour, the creature colour and the channel maps) stay static on <see cref="TintMapColorResolverService"/>. Static
    /// code reaches the container's instance through <c>GameServices.TintMapColorResolver</c>.
    /// </summary>
    public interface ITintMapColorResolverService
    {
        /// <summary>The colour the material layer shows: the saved custom or preset colour, else the standard palette colour.</summary>
        TintMapColorSelection GetEffectiveColor(uint creature, TintMapMaterialSelection selection, TintMapLayerType layer);

        /// <summary>The colour the material layer shows, as a colour value.</summary>
        TintMapColor GetEffectiveDisplayColor(uint creature, TintMapMaterialSelection selection, TintMapLayerType layer);

        /// <summary>The saved colour of the layer on the selection's palette source, or zero.</summary>
        int GetSavedColor(TintMapMaterialSelection selection, TintMapLayerType layer, bool includeGlobalColor = true);

        /// <summary>Whether the layer's saved colour is a custom colour; the colour when it is.</summary>
        bool TryGetCustomColor(TintMapMaterialSelection selection, TintMapLayerType layer, out TintMapColor color);

        /// <summary>The item's tint variables that name a material slot equivalent to the selection's.</summary>
        List<string> GetEquivalentItemTintVariables(uint item, TintMapMaterialSelection selection, TintMapLayerType layer);

        /// <summary>Whether the material slot of a source material is the destination selection's slot.</summary>
        bool AreEquipmentMaterialsEquivalent(string sourceMaterialResref, TintMapMaterialSelection destination, TintMapLayerType layer);
    }
}
