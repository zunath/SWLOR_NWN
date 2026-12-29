using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Character
{
    public class RobeModelRendererService : IRobeModelRendererService
    {
        private readonly IAppearanceRenderStateService _appearanceRenderState;

        public RobeModelRendererService(IAppearanceRenderStateService appearanceRenderState)
        {
            _appearanceRenderState = appearanceRenderState;
        }

        public RobeModelCatalog Catalog => _appearanceRenderState.GetRobeCatalog();

        public int GetBasePhenotype(uint creature) => Catalog.GetBasePhenotype((int)GetPhenoType(creature));

        public bool SupportsRgb(TintMapMaterialSelection selection) =>
            selection.ArmorPart != AppearanceArmor.Robe || Catalog.Supports(selection.ModelResref);
    }
}
