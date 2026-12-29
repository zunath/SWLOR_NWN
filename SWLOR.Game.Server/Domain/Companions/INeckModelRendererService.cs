using NWN.Native.API;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Renders the neck of a modular body the client has no authored model for, from the neck catalog the 2DAs define. Static code
    /// reaches the container's instance through <c>GameServices.NeckModelRenderer</c>.
    /// </summary>
    public interface INeckModelRendererService
    {
        /// <summary>Writes the creature's neck model and caches the projection of the equipped armor's neck for the packet writer.</summary>
        void Apply(uint creature);

        /// <summary>The authored style a rendered neck id stands for, or the style itself when it is not a rendered id.</summary>
        int GetAuthoredStyle(uint creature, int style);

        /// <summary>The neck model id the engine should serialize for the worn armor, or its authored id.</summary>
        ushort GetItemProjection(CNWSItem item);
    }
}
