using System;
using System.Collections.Generic;
using System.Linq;
using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.Item;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using ItemAppearanceType = SWLOR.NWN.API.NWScript.Enum.Item.ItemAppearanceType;

namespace SWLOR.Game.Server.Domain.Companions
{
    public class NeckModelRendererService : INeckModelRendererService
    {
        private readonly IAppearanceRenderStateService _appearanceRenderState;
        private readonly INeckAppearanceService _neckAppearance;
        private readonly IEquippedItemAppearance _equippedItemAppearance;

        public NeckModelRendererService(IAppearanceRenderStateService appearanceRenderState, INeckAppearanceService neckAppearance,
            IEquippedItemAppearance equippedItemAppearance)
        {
            _appearanceRenderState = appearanceRenderState;
            _neckAppearance = neckAppearance;
            _equippedItemAppearance = equippedItemAppearance;
        }

        private NeckModelCatalog Catalog => _appearanceRenderState.GetNeckCatalog();

        public void Apply(uint creature)
        {
            var body = _neckAppearance.GetBodyModel(creature);
            if (string.IsNullOrEmpty(body))
            {
                _appearanceRenderState.RemoveNeckProjection(creature);
                return;
            }
            var armor = GetItemInSlot(InventorySlot.Chest, creature);
            var armorStyle = GetIsObjectValid(armor)
                ? GetItemAppearance(armor, ItemAppearanceType.ArmorModel, (int)AppearanceArmor.Neck) : 0;
            var naked = Catalog.GetAuthoredStyle(body, checked((ushort)GetCreatureBodyPart(CreaturePart.Neck, creature)));
            var desired = Resolve(creature, body, naked);
            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            var native = server.GetCreatureByGameObjectID(creature);
            if (native?.m_pStats == null)
                return;
            if (native.m_cAppearance.m_pPartVariation[(int)AppearanceArmor.Neck] != desired)
            {
                native.m_cAppearance.m_pPartVariation[(int)AppearanceArmor.Neck] = desired;
                server.SetForceUpdate();
            }

            // Equipped armor is serialized separately; its neck wins over the body.
            // Cache a projection for the packet writer, leaving all persistent fields alone.
            var renderedArmor = Resolve(creature, body, checked((ushort)armorStyle));
            _appearanceRenderState.TryGetNeckProjection(creature, out var previous);
            var projection = (Item: armor, Source: checked((ushort)armorStyle), Render: renderedArmor);
            if (previous == projection)
                return;
            _appearanceRenderState.StoreNeckProjection(creature, projection);
            if (GetIsObjectValid(armor) &&
                (renderedArmor != armorStyle || previous.Item == armor && previous.Render != previous.Source))
            {
                // Publish the cache before refreshing: the nested tint application sees
                // the same projection and cannot start another equipment refresh.
                _equippedItemAppearance.Refresh(creature, armor, resetShaderOverrides: false);
            }
        }

        public int GetAuthoredStyle(uint creature, int style) =>
            style is >= 1000 and <= ushort.MaxValue
                ? Catalog.GetAuthoredStyle(_neckAppearance.GetBodyModel(creature), (ushort)style)
                : style;

        private ushort Resolve(uint creature, string body, ushort source) =>
            string.IsNullOrEmpty(body) || source == 0 ? source :
                Catalog.Resolve(body, _neckAppearance.GetModel(creature, source), source);

        public ushort GetItemProjection(CNWSItem item)
        {
            var source = item.m_nArmorModelPart[(int)AppearanceArmor.Neck];
            if (!_appearanceRenderState.TryGetNeckProjection(item.m_oidPossessor, out var projection) ||
                projection.Item != item.m_idSelf || projection.Source != source)
                return source;
            var owner = NWNXLib.g_pAppManager.m_pServerExoApp.GetCreatureByGameObjectID(item.m_oidPossessor);
            return owner?.m_cAppearance.m_oidChestItem == item.m_idSelf ? projection.Render : source;
        }
    }
}
