using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// The runtime state of the appearance renderers: the head scales captured while a helmet renders through the
    /// head, the model catalogs read from the 2DAs when the module loads, the armor part projections the native packet
    /// writer reads, and the cache of which part preview pictures exist. The rendering logic is in the Companions
    /// <c>HelmetModelRenderer</c>, <c>NeckModelRenderer</c>, <c>PartSkinModelRenderer</c> and <c>ShoulderModelRenderer</c> classes,
    /// the <c>RobeModelRenderer</c> beside this service, and the <c>AppearancePreview</c> Feature class.
    /// </summary>
    public interface IAppearanceRenderStateService
    {
        NeckModelCatalog GetNeckCatalog();

        void SetNeckCatalog(NeckModelCatalog catalog);

        bool TryGetNeckProjection(uint creature, out (uint Item, ushort Source, ushort Render) projection);

        void RemoveNeckProjection(uint creature);

        /// <summary>Holds the projection, first dropping the entries of invalid creatures once the table is large.</summary>
        void StoreNeckProjection(uint creature, (uint Item, ushort Source, ushort Render) projection);

        PartSkinModelCatalog GetPartSkinCatalog();

        void SetPartSkinCatalog(PartSkinModelCatalog catalog);

        bool TryGetPartSkinProjection(uint creature, AppearanceArmor part, out (uint Item, ushort Source, ushort Render) projection);

        bool RemovePartSkinProjection(uint creature, AppearanceArmor part);

        void StorePartSkinProjection(uint creature, AppearanceArmor part, (uint Item, ushort Source, ushort Render) projection);

        /// <summary>Drops the entries of invalid creatures once the table reaches its prune size, which then grows.</summary>
        void PrunePartSkinProjections();

        ShoulderModelCatalog GetShoulderCatalog();

        void SetShoulderCatalog(ShoulderModelCatalog catalog);

        bool TryGetShoulderProjection(uint creature, AppearanceArmor part, out (uint Item, ushort Source, ushort Render) projection);

        void RemoveShoulderProjection(uint creature, AppearanceArmor part);

        void StoreShoulderProjection(uint creature, AppearanceArmor part, (uint Item, ushort Source, ushort Render) projection);

        /// <summary>Drops the entries of invalid creatures once the table is large.</summary>
        void PruneShoulderProjections();

        RobeModelCatalog GetRobeCatalog();

        void SetRobeCatalog(RobeModelCatalog catalog);

        /// <summary>Whether the appearance editor preview picture with this resref exists in the loaded haks.</summary>
        bool PictureExists(string resref);
    }
}
