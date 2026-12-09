using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The tint map materials of a model and the slots two models share, read from the tables the module load read from the
    /// 2DAs. The layer definitions and the palette arithmetic stay static on <see cref="TintMapMaterialRegistryService"/>, which the
    /// toolset reads without a container. Static code reaches the container's instance through <c>GameServices.TintMapMaterialRegistry</c>.
    /// </summary>
    public interface ITintMapMaterialRegistryService
    {
        /// <summary>The materials of a model, or none.</summary>
        IReadOnlyList<TintMapMaterialDefinition> GetMaterials(string modelResref);

        bool AreEquipmentMaterialSlotsEquivalent(
            string sourceMaterialResref,
            string destinationModelResref,
            string destinationMaterialResref,
            TintMapLayerType layer);

        IReadOnlyList<string> GetEquivalentEquipmentMaterialResrefs(
            string sourceModelResref,
            string sourceMaterialResref,
            TintMapLayerType layer);

        bool IsEquipmentMaterialExclusiveToArmorPart(
            string materialResref,
            TintMapLayerType layer,
            AppearanceArmor armorPart);
    }
}
