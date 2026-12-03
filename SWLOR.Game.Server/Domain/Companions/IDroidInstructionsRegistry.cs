namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Where the droid instruction rules register with the companion lookup. Character's services take the lookup, and the
    /// rules read the perks those services hold, so the lookup cannot take the rules by its constructor (supply rule 3 of
    /// MaintainabilityRefactorDomainOrder.md): <see cref="DroidInstructionsService"/> registers at boot and the lookup builds
    /// the droid controller reader with it.
    /// </summary>
    public interface IDroidInstructionsRegistry
    {
        /// <summary>Gives the lookup the droid instruction rules its controller reader applies.</summary>
        void RegisterInstructions(IDroidInstructionsService instructions);
    }
}
