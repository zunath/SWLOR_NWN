using System;
using System.Collections.Generic;
using System.Collections.Immutable;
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
    public class ShoulderModelRendererService : IShoulderModelRendererService
    {
        private readonly IAppearanceRenderStateService _appearanceRenderState;
        private readonly INeckAppearanceService _neckAppearance;
        private readonly IEquippedItemAppearance _equippedItemAppearance;

        public ShoulderModelRendererService(IAppearanceRenderStateService appearanceRenderState, INeckAppearanceService neckAppearance,
            IEquippedItemAppearance equippedItemAppearance)
        {
            _appearanceRenderState = appearanceRenderState;
            _neckAppearance = neckAppearance;
            _equippedItemAppearance = equippedItemAppearance;
        }

        private ShoulderModelCatalog Catalog => _appearanceRenderState.GetShoulderCatalog();
        private static readonly ImmutableArray<AppearanceArmor> Parts =
            ImmutableArray.Create(AppearanceArmor.LeftShoulder, AppearanceArmor.RightShoulder);


        public void Apply(uint creature)
        {
            var body = _neckAppearance.GetBodyModel(creature);
            if (string.IsNullOrEmpty(body))
            {
                foreach (var part in Parts)
                    _appearanceRenderState.RemoveShoulderProjection(creature, part);
                return;
            }
            var armor = GetItemInSlot(InventorySlot.Chest, creature);
            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            var native = server.GetCreatureByGameObjectID(creature);
            if (native?.m_pStats == null)
                return;
            var refresh = false;
            foreach (var part in Parts)
            {
                var naked = Catalog.GetAuthoredStyle(body, part,
                    checked((ushort)GetCreatureBodyPart((CreaturePart)(int)part, creature)));
                var desired = Resolve(body, part, naked);
                if (native.m_cAppearance.m_pPartVariation[(int)part] != desired)
                {
                    native.m_cAppearance.m_pPartVariation[(int)part] = desired;
                    server.SetForceUpdate();
                }
                var source = GetIsObjectValid(armor)
                    ? checked((ushort)GetItemAppearance(armor, ItemAppearanceType.ArmorModel, (int)part)) : (ushort)0;
                var rendered = Resolve(body, part, source);
                _appearanceRenderState.TryGetShoulderProjection(creature, part, out var previous);
                var projection = (Item: armor, Source: source, Render: rendered);
                if (previous == projection)
                    continue;
                _appearanceRenderState.StoreShoulderProjection(creature, part, projection);
                refresh |= GetIsObjectValid(armor) &&
                           (rendered != source || previous.Item == armor && previous.Render != previous.Source);
            }
            _appearanceRenderState.PruneShoulderProjections();
            // Publish both projections before refreshing, so nested tint application terminates.
            if (refresh)
                _equippedItemAppearance.Refresh(creature, armor, resetShaderOverrides: false);
        }

        private ushort Resolve(string body, AppearanceArmor part, ushort source)
        {
            var side = part == AppearanceArmor.LeftShoulder ? 'l' : 'r';
            return source == 0 ? source : Catalog.Resolve(body, $"pmh0_sho{side}{source:D3}", source);
        }

        public int GetAuthoredStyle(uint creature, AppearanceArmor part, int style) =>
            style is >= 1000 and <= ushort.MaxValue
                ? Catalog.GetAuthoredStyle(_neckAppearance.GetBodyModel(creature), part, (ushort)style) : style;

        public ushort GetItemProjection(CNWSItem item, AppearanceArmor part)
        {
            var source = item.m_nArmorModelPart[(int)part];
            if (!_appearanceRenderState.TryGetShoulderProjection(item.m_oidPossessor, part, out var projection) ||
                projection.Item != item.m_idSelf || projection.Source != source)
                return source;
            var owner = NWNXLib.g_pAppManager.m_pServerExoApp.GetCreatureByGameObjectID(item.m_oidPossessor);
            return owner?.m_cAppearance.m_oidChestItem == item.m_idSelf ? projection.Render : source;
        }
    }
}
