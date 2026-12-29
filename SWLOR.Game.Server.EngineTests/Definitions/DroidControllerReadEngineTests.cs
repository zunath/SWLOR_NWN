using System;
using System.Diagnostics;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.DroidService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static partial class DroidInventoryEngineTests
    {
        private const int ControllerReadCount = 1000;

        [EngineTest("Droid combat lookups do not re-read the controller and follow its changes", Category = "DroidCombat", TimeoutSeconds = 90f)]
        public static async Task ControllerIsReadOnce(EngineTestContext ctx)
        {
            var owner = ctx.SpawnCreature("civilian");
            await ctx.WaitFrameAsync();
            var controller = await CreateController(ctx, owner);
            await ctx.ExecuteInCreatureContextAsync(owner, () =>
            {
                foreach (var (stat, value) in new[]
                         {
                             (DroidStatSubType.Tier, 5), (DroidStatSubType.AISlots, 20), (DroidStatSubType.Rifle, 45),
                             (DroidStatSubType.Pistol, 45), (DroidStatSubType.Armor, 45)
                         })
                    AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.DroidStat, (int)stat, value), controller);
                var constructed = Droid.LoadConstructedDroid(controller);
                foreach (var (slot, resref) in _savedDroidLoadout)
                {
                    var item = CreateItemOnObject(resref, owner);
                    ctx.Assert(GetIsObjectValid(item), $"The {resref} loadout item exists");
                    constructed.EquippedItems[slot] = ObjectPlugin.Serialize(item);
                    DestroyObject(item);
                }
                constructed.LearnedPerks.Add(new DroidPerk(PerkType.MedKit, 1));
                constructed.ActivePerks.Add(new DroidPerk(PerkType.MedKit, 1));
                Droid.SaveInstructions(controller, constructed);
            });
            await ctx.WaitFrameAsync();

            const int rifleRank = 45;
            var droid = await Spawn(ctx, owner, controller);
            try
            {
                ctx.AssertEqual(1, Perk.GetPerkLevel(droid, PerkType.MedKit), "The summoned droid has its programmed instruction");
                ctx.AssertEqual(rifleRank, Skill.GetCreatureSkillRank(droid, SkillType.Rifle), "The summoned droid has its controller's Rifle rank");

                // The first lookup may read the controller; the rest must not parse it again.
                var allocated = GC.GetAllocatedBytesForCurrentThread();
                var elapsed = Stopwatch.StartNew();
                for (var count = 0; count < ControllerReadCount; count++)
                    Perk.GetPerkLevel(droid, PerkType.MedKit);
                elapsed.Stop();
                allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
                ctx.Log($"{ControllerReadCount} droid perk lookups: {elapsed.Elapsed.TotalMilliseconds:0.00} ms, {allocated / 1024} KB allocated, " +
                        $"record {GetLocalString(controller, "CONSTRUCTED_DROID").Length / 1024} KB");
                ctx.Assert(allocated < ControllerReadCount * 1024L, $"Lookups do not parse the controller each time ({allocated / 1024} KB allocated)");

                // Every write to the record goes through SaveConstructedDroid, so the next lookup sees it.
                await ctx.ExecuteInCreatureContextAsync(owner, () =>
                {
                    AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.Rifle, 1), controller);
                    var constructed = Droid.LoadConstructedDroid(controller);
                    constructed.ActivePerks.Clear();
                    constructed.ActivePerks.Add(new DroidPerk(PerkType.MedKit, 2));
                    Droid.SaveInstructions(controller, constructed);
                });
                ctx.AssertEqual(2, Perk.GetPerkLevel(droid, PerkType.MedKit), "A reprogrammed instruction reaches the droid");
                ctx.AssertEqual(rifleRank + 1, Skill.GetCreatureSkillRank(droid, SkillType.Rifle), "A changed skill reaches the droid");
            }
            finally
            {
                await Dismiss(ctx, owner, droid);
            }

            await ctx.ExecuteInCreatureContextAsync(owner, () =>
            {
                var constructed = Droid.LoadConstructedDroid(controller);
                constructed.ActivePerks.Clear();
                Droid.SaveInstructions(controller, constructed);
            });
            droid = await Spawn(ctx, owner, controller);
            try
            {
                ctx.AssertEqual(0, Perk.GetPerkLevel(droid, PerkType.MedKit), "A new summon uses the controller's current instructions");
                ctx.AssertEqual(rifleRank + 1, Skill.GetCreatureSkillRank(droid, SkillType.Rifle), "A new summon uses the controller's current skills");
            }
            finally
            {
                await Dismiss(ctx, owner, droid);
            }
        }
    }
}
