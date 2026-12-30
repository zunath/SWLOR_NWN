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

                ctx.Log($"Droid record: {GetLocalString(controller, "CONSTRUCTED_DROID").Length / 1024} KB");
                // The lookups above may have read the controller; these must not parse it again.
                AssertDoesNotReadController(ctx, "perk", () => Perk.GetPerkLevel(droid, PerkType.MedKit));
                AssertDoesNotReadController(ctx, "skill", () => Skill.GetCreatureSkillRank(droid, SkillType.Rifle));

                // Saving the record is enough for the next lookup to see the change.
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

                // A writer that does not save the record refreshes the droid itself.
                await ctx.ExecuteInCreatureContextAsync(owner, () =>
                {
                    AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.Rifle, 1), controller);
                    ctx.Assert(Droid.RefreshDetails(controller), "The summoned droid's details were kept");
                });
                ctx.AssertEqual(rifleRank + 2, Skill.GetCreatureSkillRank(droid, SkillType.Rifle), "A refreshed skill reaches the droid");
            }
            finally
            {
                await Dismiss(ctx, owner, droid);
            }

            ctx.Assert(!Droid.RefreshDetails(controller), "Nothing is kept for a dismissed droid");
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
                ctx.AssertEqual(rifleRank + 2, Skill.GetCreatureSkillRank(droid, SkillType.Rifle), "A new summon uses the controller's current skills");
            }
            finally
            {
                await Dismiss(ctx, owner, droid);
            }
        }

        private static void AssertDoesNotReadController(EngineTestContext ctx, string label, Action lookup)
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var elapsed = Stopwatch.StartNew();
            for (var count = 0; count < ControllerReadCount; count++)
                lookup();
            elapsed.Stop();
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            var result = $"{ControllerReadCount} droid {label} lookups: {elapsed.Elapsed.TotalMilliseconds:0.00} ms, {allocated / 1024} KB allocated";
            ctx.Log(result);
            ctx.Assert(allocated < ControllerReadCount * 1024L, $"Lookups do not read the controller each time ({result})");
        }
    }
}
