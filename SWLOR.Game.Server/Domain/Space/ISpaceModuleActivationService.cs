using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The activation of a fitted ship module from its feat: the checks, the module's own code, the recast and the capacitor it
    /// costs. A part of <c>Space</c>.
    /// </summary>
    public interface ISpaceModuleActivationService
    {
        void HandleShipModuleFeats();

        /// <summary>Validates and activates the fitted module, then publishes its paid hardware deadline through the regular recast display.</summary>
        void ActivateShipModule(uint activator, FeatType feat);
    }
}
