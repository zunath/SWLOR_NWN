namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// The robe body catalog the 2DAs define, and the questions the appearance code asks of it. Static code reaches the container's
    /// instance through <c>GameServices.RobeModelRenderer</c>.
    /// </summary>
    public interface IRobeModelRendererService
    {
        /// <summary>The robe model catalog the module load read from the 2DAs.</summary>
        RobeModelCatalog Catalog { get; }

        /// <summary>The phenotype the creature's body is generated from: its own, or the one a robe phenotype stands on.</summary>
        int GetBasePhenotype(uint creature);

        /// <summary>Whether the selection can show exact RGB: any selection that is not a robe, or a robe the catalog supports.</summary>
        bool SupportsRgb(TintMapMaterialSelection selection);
    }
}
