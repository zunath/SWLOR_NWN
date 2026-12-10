namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The answers the appearance code asks of the engine's resources and 2DAs again and again. The server loads its haks
    /// once at boot and never adds models or phenotypes afterwards, so each answer holds for the whole run. Static callers
    /// reach the container's instance through <c>GameServices.ModelLookup</c>.
    /// </summary>
    public interface IModelLookupService
    {
        /// <summary>Whether the model resolves to a model the client can load (a LOD chain that ends on an MDL).</summary>
        bool ModelExists(string model);

        /// <summary>The phenotype whose parts a phenotype shares, from <c>phenotype.2da</c>; 0 when the row has none.</summary>
        int GetDefaultPhenotype(int phenotype);
    }
}
