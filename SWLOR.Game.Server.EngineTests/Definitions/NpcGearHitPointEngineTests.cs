using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// An NPC's maximum HP is its skin's NPCHP budget (or its blueprint maximum) plus the HP on its worn gear. Gear HP
    /// used to be kept as a running total on the skin, so production logged "Unable to align NPC HP budget" whenever a
    /// change was skipped (DM possession) or a DM-saved creature carried an old total (a 500 HP Jedi Consular at 50).
    /// </summary>
    public static class NpcGearHitPointEngineTests
    {
        private const string Category = "NpcGearHitPoints";
        private const int GearHitPoints = 50;

        [EngineTest("Gear HP adds to an NPC's blueprint maximum when its skin has no HP budget", Category = Category, TimeoutSeconds = 60f)]
        public static async Task GearHitPointsAddToBlueprintMaximum(EngineTestContext ctx)
        {
            // The Jedi Consular's skin (vnpcssorc3) carries no NPCHP budget; its 500 HP come from the blueprint.
            var npc = ctx.SpawnCreature("vnpcjedicons3");
            await ctx.WaitFrameAsync();
            var blueprintMaxHP = GetMaxHitPoints(npc);
            ctx.AssertEqual(500, blueprintMaxHP, "the blueprint maximum");

            var belt = await CreateHitPointItemAsync(ctx, npc, "advent_belt", GearHitPoints);
            await EquipAsync(ctx, npc, belt, InventorySlot.Belt);
            ctx.AssertEqual(blueprintMaxHP + GearHitPoints, GetMaxHitPoints(npc), "the belt adds its HP to the blueprint maximum");

            await UnequipAsync(ctx, npc, belt);
            ctx.AssertEqual(blueprintMaxHP, GetMaxHitPoints(npc), "removing the belt returns the blueprint maximum");
        }

        [EngineTest("Repeated gear changes leave an NPC's skin HP budget and maximum unchanged", Category = Category, TimeoutSeconds = 90f)]
        public static async Task GearChangesKeepTheSkinBudget(EngineTestContext ctx)
        {
            // gizka_sk carries a 388 NPCHP budget. Gear used to be added to and taken off a copy of it on the skin, so a
            // change the handlers skipped (a DM possessing the gizka) left production at "Expected 88" (388 - 300).
            var npc = ctx.SpawnCreature("gizka");
            await ctx.WaitFrameAsync();
            var skin = GetItemInSlot(InventorySlot.CreatureArmor, npc);
            ctx.AssertEqual(388, Stat.GetNPCSkinHPBudget(skin), "the skin's blueprint budget");
            ctx.AssertEqual(388, GetMaxHitPoints(npc), "the budget is the maximum");

            var belt = await CreateHitPointItemAsync(ctx, npc, "advent_belt", 100, 5);
            for (var round = 0; round < 2; round++)
            {
                await EquipAsync(ctx, npc, belt, InventorySlot.Belt);
                ctx.AssertEqual(388 + 500, GetMaxHitPoints(npc), "all five 100 HP bonuses count");
                await UnequipAsync(ctx, npc, belt);
                ctx.AssertEqual(388, GetMaxHitPoints(npc), "removing the belt returns the budget");
            }

            ctx.AssertEqual(388, Stat.GetNPCSkinHPBudget(skin), "gear never rewrites the skin's budget");
        }

        [EngineTest("Replacing HP gear with a plain item leaves the maximum matching the worn gear", Category = Category, TimeoutSeconds = 60f)]
        public static async Task PlainItemReplacingHPGearMatchesWornGear(EngineTestContext ctx)
        {
            // A swap raises no unequip event for the replaced item. The equip validator refuses equips into an occupied
            // slot today, so the HP belt stays worn and counted; after it comes off, the plain belt adds nothing.
            var npc = ctx.SpawnCreature("vnpcjedicons3");
            await ctx.WaitFrameAsync();
            var hpBelt = await CreateHitPointItemAsync(ctx, npc, "advent_belt", GearHitPoints);
            await EquipAsync(ctx, npc, hpBelt, InventorySlot.Belt);
            ctx.AssertEqual(500 + GearHitPoints, GetMaxHitPoints(npc), "the HP belt counts");

            var plainBelt = await CreateHitPointItemAsync(ctx, npc, "advent_belt", GearHitPoints, 0);
            await ctx.ExecuteInCreatureContextAsync(npc, () => ActionEquipItem(plainBelt, InventorySlot.Belt));
            await ctx.DelaySecondsAsync(1.5f);
            var worn = GetItemInSlot(InventorySlot.Belt, npc);
            ctx.AssertEqual(500 + (worn == hpBelt ? GearHitPoints : 0), GetMaxHitPoints(npc), "the maximum counts only the worn belt");

            if (worn == hpBelt)
            {
                await UnequipAsync(ctx, npc, hpBelt);
                await EquipAsync(ctx, npc, plainBelt, InventorySlot.Belt);
            }
            ctx.AssertEqual(500, GetMaxHitPoints(npc), "the plain belt adds nothing");
        }

        [EngineTest("A DM-saved creature carrying the old gear HP total spawns with its blueprint HP plus its gear", Category = Category, TimeoutSeconds = 90f)]
        public static async Task SavedCreatureWithLegacyTotalIsRepaired(EngineTestContext ctx)
        {
            // Production daily: "vnpcjedicons3. Expected 50, received 181". A DM saved a Jedi Consular wearing a 50 HP
            // tunic while the old gear code had written 50 as its skin budget and the 181 HP floor as its base HP.
            var npc = ctx.SpawnCreature("vnpcjedicons3");
            // DM-spawned creatures get the SWLOR spawn script, which their saved copies run when created.
            await ctx.ExecuteInCreatureContextAsync(npc, () => SpawnObject.PrepareDMSpawnedCreature(npc));
            await ctx.WaitFrameAsync();
            var tunic = await CreateHitPointItemAsync(ctx, npc, "advent_belt", GearHitPoints);
            await EquipAsync(ctx, npc, tunic, InventorySlot.Belt);
            var skin = GetItemInSlot(InventorySlot.CreatureArmor, npc);
            await ctx.ExecuteInCreatureContextAsync(npc, () =>
            {
                AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.NPCHP, -1, GearHitPoints), skin);
                DeleteLocalInt(npc, CreatureStatService.NPCBaseMaxHitPointsVariable);
                ObjectPlugin.SetMaxHitPoints(npc, 1);
            });
            ctx.AssertEqual(181, GetMaxHitPoints(npc), "the saved state: the Vitality floor");

            // Spawn it the way the Creature Manager does.
            var copy = OBJECT_INVALID;
            await ctx.ExecuteInCreatureContextAsync(npc, () =>
            {
                var deserialized = ObjectPlugin.Deserialize(ObjectPlugin.Serialize(npc));
                copy = CopyObject(deserialized, ctx.GetArenaLocation(2f));
                DestroyObject(deserialized);
            });
            ctx.Assert(GetIsObjectValid(copy), "copy the saved creature");
            ctx.Track(copy);
            await ctx.WaitUntilAsync(() => GetMaxHitPoints(copy) != 181, 5f, "the copy's spawn to repair its HP");
            await ctx.WaitFrameAsync();

            ctx.AssertEqual(500 + GearHitPoints, GetMaxHitPoints(copy), "the blueprint's 500 HP plus the tunic");
            ctx.AssertEqual(500 + GearHitPoints, ObjectPlugin.GetCurrentHitPoints(copy), "spawned at full HP");
            ctx.AssertEqual(0, Stat.GetNPCSkinHPBudget(GetItemInSlot(InventorySlot.CreatureArmor, copy)), "the old total is gone");

            var copiedTunic = GetItemInSlot(InventorySlot.Belt, copy);
            await UnequipAsync(ctx, copy, copiedTunic);
            ctx.AssertEqual(500, GetMaxHitPoints(copy), "removing the tunic returns the blueprint maximum");
        }

        private static async Task<uint> CreateHitPointItemAsync(EngineTestContext ctx, uint creature, string resref, int hitPoints, int bonuses = 1)
        {
            var item = OBJECT_INVALID;
            await ctx.ExecuteInCreatureContextAsync(creature, () => item = CreateItemOnObject(resref, creature));
            await ctx.WaitFrameAsync();
            ctx.Assert(GetIsObjectValid(item), $"create a real {resref}");
            ctx.Track(item);
            for (var property = GetFirstItemProperty(item); GetIsItemPropertyValid(property); property = GetFirstItemProperty(item))
                RemoveItemProperty(item, property);
            for (var bonus = 0; bonus < bonuses; bonus++)
                AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.HPBonus, -1, hitPoints), item);
            return item;
        }

        private static async Task EquipAsync(EngineTestContext ctx, uint creature, uint item, InventorySlot slot)
        {
            await ctx.ExecuteInCreatureContextAsync(creature, () => ActionEquipItem(item, slot));
            await ctx.WaitUntilAsync(() => GetItemInSlot(slot, creature) == item, 10f, $"equip {GetResRef(item)}");
            await ctx.WaitFrameAsync();
        }

        private static async Task UnequipAsync(EngineTestContext ctx, uint creature, uint item)
        {
            var slot = ItemInventory.GetItemSlot(creature, item);
            await ctx.ExecuteInCreatureContextAsync(creature, () => ActionUnequipItem(item));
            await ctx.WaitUntilAsync(() => GetItemInSlot(slot, creature) != item, 10f, $"unequip {GetResRef(item)}");
            await ctx.WaitFrameAsync();
        }
    }
}
