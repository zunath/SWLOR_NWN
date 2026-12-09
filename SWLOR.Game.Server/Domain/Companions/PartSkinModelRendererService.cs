using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.NWN.API.NWScript.Enum.Item;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using ItemAppearanceType = SWLOR.NWN.API.NWScript.Enum.Item.ItemAppearanceType;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Projects equipped armor parts whose external skins would bind to shifted bones on a robe body
    /// onto aliases compiled for that body's skeleton. Necks and male human shoulders have their own renderers.
    /// Naked body parts keep their authored IDs: the appearance editor and droid records read them directly.
    /// </summary>
    public class PartSkinModelRendererService : IPartSkinModelRendererService
    {
        private readonly IAppearanceRenderStateService _appearanceRenderState;
        private readonly INeckAppearanceService _neckAppearance;
        private readonly IEquippedItemAppearance _equippedItemAppearance;

        public PartSkinModelRendererService(IAppearanceRenderStateService appearanceRenderState, INeckAppearanceService neckAppearance,
            IEquippedItemAppearance equippedItemAppearance)
        {
            _appearanceRenderState = appearanceRenderState;
            _neckAppearance = neckAppearance;
            _equippedItemAppearance = equippedItemAppearance;
        }

        private PartSkinModelCatalog Catalog => _appearanceRenderState.GetPartSkinCatalog();
        public static readonly ImmutableArray<AppearanceArmor> Parts = PartSkinModelCatalog.PartNames.Select(pair => pair.Part).ToImmutableArray();


        public void Apply(uint creature)
        {
            var body = _neckAppearance.GetBodyModel(creature);
            var armor = GetItemInSlot(InventorySlot.Chest, creature);
            if (string.IsNullOrEmpty(body) || !GetIsObjectValid(armor))
            {
                foreach (var part in Parts)
                    _appearanceRenderState.RemovePartSkinProjection(creature, part);
                return;
            }
            var refresh = false;
            foreach (var part in Parts)
            {
                var source = checked((ushort)GetItemAppearance(armor, ItemAppearanceType.ArmorModel, (int)part));
                var rendered = Catalog.Resolve(body, part, source);
                var projected = _appearanceRenderState.TryGetPartSkinProjection(creature, part, out var previous);
                if (rendered == source)
                {
                    // A dropped alias must be resent for the same armor (robe removed or part changed).
                    if (_appearanceRenderState.RemovePartSkinProjection(creature, part))
                        refresh |= previous.Item == armor;
                    continue;
                }
                var projection = (Item: armor, Source: source, Render: rendered);
                if (projected && previous == projection)
                    continue;
                _appearanceRenderState.StorePartSkinProjection(creature, part, projection);
                refresh = true;
            }
            // Pruning (and growing past the live population) lives with the projection table.
            _appearanceRenderState.PrunePartSkinProjections();
            // Publish every projection before refreshing, so nested tint application terminates.
            if (refresh)
                _equippedItemAppearance.Refresh(creature, armor, resetShaderOverrides: false);
        }

        public ushort GetItemProjection(CNWSItem item, AppearanceArmor part, ushort source)
        {
            if (!_appearanceRenderState.TryGetPartSkinProjection(item.m_oidPossessor, part, out var projection) ||
                projection.Item != item.m_idSelf || projection.Source != source)
                return source;
            var owner = NWNXLib.g_pAppManager.m_pServerExoApp.GetCreatureByGameObjectID(item.m_oidPossessor);
            return owner?.m_cAppearance.m_oidChestItem == item.m_idSelf ? projection.Render : source;
        }
    }
}
