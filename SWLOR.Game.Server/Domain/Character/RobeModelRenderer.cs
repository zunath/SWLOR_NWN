using SWLOR.NWN.API.NWScript.Enum.Item;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Domain.Character
{
    public static class RobeModelRenderer
    {
        private static RobeModelCatalog Catalog => AppearanceRenderState.GetRobeCatalog();

        public static int GetBasePhenotype(uint creature) => Catalog.GetBasePhenotype((int)GetPhenoType(creature));

        public static bool SupportsRgb(TintMapMaterialSelection selection) =>
            selection.ArmorPart != AppearanceArmor.Robe || Catalog.Supports(selection.ModelResref);
    }
}
