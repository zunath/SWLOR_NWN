using NWN.Native.API;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Renders the shoulders of a modular body the client has no authored model for, from the shoulder catalog the 2DAs define. Static
    /// code reaches the container's instance through <c>GameServices.ShoulderModelRenderer</c>.
    /// </summary>
    public interface IShoulderModelRendererService
    {
        /// <summary>Writes the creature's shoulder models and caches the projections of the equipped armor's shoulders for the packet writer.</summary>
        void Apply(uint creature);

        /// <summary>The authored style a rendered shoulder id stands for, or the style itself when it is not a rendered id.</summary>
        int GetAuthoredStyle(uint creature, AppearanceArmor part, int style);

        /// <summary>The shoulder model id the engine should serialize for the worn armor, or its authored id.</summary>
        ushort GetItemProjection(CNWSItem item, AppearanceArmor part);
    }
}
