using System.Linq;
using System.Threading.Tasks;
using NWN.Native.API;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using AppearanceType = SWLOR.NWN.API.NWScript.Enum.AppearanceType;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using ItemAppearanceType = SWLOR.NWN.API.NWScript.Enum.Item.ItemAppearanceType;
using Gender = SWLOR.NWN.API.NWScript.Enum.Gender;

namespace SWLOR.Game.Server.EngineTests.Definitions;

public static class ShoulderAppearanceEngineTests
{
    [EngineTest("Non-modular creatures skip shoulder body-part projection", Category = "Shoulder", TimeoutSeconds = 30f)]
    public static async Task NonModularCreatureShoulders(EngineTestContext ctx)
    {
        var creature = ctx.SpawnCreature("nw_rat001");
        await ctx.ExecuteInCreatureContextAsync(creature, () =>
        {
            ctx.Assert(string.IsNullOrEmpty(NeckAppearance.GetBodyModel(creature)), "The fixture has no modular body skeleton");
            ShoulderModelRenderer.Apply(creature);
            ctx.Assert(GetIsObjectValid(creature), "Shoulder projection leaves the non-modular creature intact");
        });
    }

    [EngineTest("Shoulder packets follow robe skeletons and retain authored armor", Category = "Shoulder", TimeoutSeconds = 60f)]
    public static async Task EquippedShoulderPackets(EngineTestContext ctx)
    {
        var creature = ctx.SpawnCreature("civilian");
        await ctx.WaitUntilAsync(() => GetIsObjectValid(GetItemInSlot(InventorySlot.Chest, creature)), 10f, "outfit equip");
        await ctx.ExecuteInCreatureContextAsync(creature, () =>
        {
            SetCreatureAppearanceType(creature, AppearanceType.Human);
            SetGender(creature, Gender.Male);
            var armor = GetItemInSlot(InventorySlot.Chest, creature);
            var item = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(armor).AsNWSItem();
            var colors = Enumerable.Range(0, 120).Select(i => GetItemAppearance(armor, ItemAppearanceType.ArmorColor, i)).ToArray();
            for (var cycle = 0; cycle < 2; cycle++)
            foreach (var style in new[] { 6, 13, 140, 141, 185, 256, 258, 260 })
            foreach (var robe in new[] { 200, 3, 0 })
            {
                ItemAppearanceRefreshService.Set(armor, ItemAppearanceType.ArmorModel, (int)AppearanceArmor.LeftShoulder, style);
                ItemAppearanceRefreshService.Set(armor, ItemAppearanceType.ArmorModel, (int)AppearanceArmor.RightShoulder, style);
                ItemAppearanceRefreshService.Set(armor, ItemAppearanceType.ArmorModel, (int)AppearanceArmor.Robe, robe);
                EquippedItemAppearance.Refresh(creature, armor);
                var packet = NeckAppearancePacket.Read(item);
                foreach (var part in new[] { AppearanceArmor.LeftShoulder, AppearanceArmor.RightShoulder })
                {
                    var projected = packet.Parts[(int)part];
                    ctx.AssertEqual(ShoulderModelRenderer.GetItemProjection(item, part), projected, "Native shoulder packet projection");
                    ctx.AssertEqual(style, GetItemAppearance(armor, ItemAppearanceType.ArmorModel, (int)part), "Packet writer restores authored shoulder ID");
                    if (robe == 0)
                        ctx.AssertEqual((ushort)style, projected, "Removing the robe restores the base shoulder");
                    else
                        ctx.Assert(projected >= 1000, $"A robe skeleton uses its remapped shoulder skin (style {style}, robe {robe}, {part}: {projected}, stored robe {GetItemAppearance(armor, ItemAppearanceType.ArmorModel, (int)AppearanceArmor.Robe)})");
                }
                ctx.Assert(colors.SequenceEqual(packet.Colors.Select(v => (int)v)), "All armor dyes survive projection");
                ctx.AssertEqual(creature, item.m_oidPossessor, "Packet serialization preserves armor ownership");
            }
        });
    }
}
