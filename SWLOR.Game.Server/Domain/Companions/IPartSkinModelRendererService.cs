using NWN.Native.API;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Projects the equipped armor parts whose external skins would bind to shifted bones on a robe body onto aliases compiled for that
    /// body's skeleton. The part list stays static on <see cref="PartSkinModelRendererService"/>. Static code reaches the container's
    /// instance through <c>GameServices.PartSkinModelRenderer</c>.
    /// </summary>
    public interface IPartSkinModelRendererService
    {
        /// <summary>Caches the projections of the equipped armor's parts for the packet writer and refreshes the armor when one changed.</summary>
        void Apply(uint creature);

        /// <summary>The part model id the engine should serialize for the worn armor, or its authored id.</summary>
        ushort GetItemProjection(CNWSItem item, AppearanceArmor part, ushort source);
    }
}
