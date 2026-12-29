using System.Collections.Generic;
using System.Threading.Tasks;
using NWN.Native.API;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Service;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class DMLimboEnmityEngineTests
    {
        private const byte DungeonMasterLimboMinor = 0x26;

        [EngineTest("DM limbo removes the creature from every enmity table", Category = "DMLimbo", TimeoutSeconds = 45f)]
        public static async Task LimboClearsEnmity(EngineTestContext ctx)
        {
            using var dm = await PlayerAbilityFixture.CreateAsync(ctx, 6f);
            var limboed = ctx.SpawnCreature("civilian", 2f);
            var bystander = ctx.SpawnCreature("civilian", -2f);
            await ctx.DelaySecondsAsync(1f);

            try
            {
                await ctx.ExecuteInCreatureContextAsync(dm.Creature, () =>
                {
                    Enmity.ModifyEnmity(bystander, limboed, 50);
                    Enmity.ModifyEnmity(limboed, bystander, 50);
                    ctx.Assert(Enmity.GetEnmityTable(bystander).ContainsKey(limboed), "setup puts the creature on the bystander's enmity table");

                    ctx.Assert(DungeonMasterMessage.Send(ctx, dm.Creature, DungeonMasterLimboMinor, limboed),
                        "engine consumed the whole DM limbo message");

                    AssertInLimbo(ctx, limboed);
                    ctx.AssertEqual(0, Enmity.GetEnmityTable(limboed).Count, "limboed creature's enmity table size");
                    ctx.Assert(!Enmity.GetEnmityTable(bystander).ContainsKey(limboed), "limboed creature is removed from the bystander's enmity table");
                });
            }
            finally
            {
                await DestroyLimboedAsync(ctx, dm.Creature, limboed);
            }
        }

        [EngineTest("DM group limbo clears every target's enmity and keeps unrelated enmity", Category = "DMLimbo", TimeoutSeconds = 45f)]
        public static async Task GroupLimboClearsOnlyTargetEnmity(EngineTestContext ctx)
        {
            using var dm = await PlayerAbilityFixture.CreateAsync(ctx, 6f);
            var first = ctx.SpawnCreature("civilian", 2f);
            var second = ctx.SpawnCreature("civilian", 2f, 2f);
            var bystander = ctx.SpawnCreature("civilian", -2f);
            var unrelated = ctx.SpawnCreature("civilian", -2f, 2f);
            await ctx.DelaySecondsAsync(1f);

            try
            {
                await ctx.ExecuteInCreatureContextAsync(dm.Creature, () =>
                {
                    foreach (var target in new[] { first, second })
                    {
                        Enmity.ModifyEnmity(bystander, target, 50);
                        Enmity.ModifyEnmity(target, bystander, 50);
                    }
                    Enmity.ModifyEnmity(unrelated, bystander, 30);

                    ctx.Assert(DungeonMasterMessage.Send(ctx, dm.Creature, DungeonMasterLimboMinor, first, second),
                        "engine consumed the whole DM limbo message");

                    foreach (var target in new[] { first, second })
                    {
                        AssertInLimbo(ctx, target);
                        ctx.AssertEqual(0, Enmity.GetEnmityTable(target).Count, "limboed creature's enmity table size");
                        ctx.Assert(!Enmity.GetEnmityTable(bystander).ContainsKey(target), "limboed creature is removed from the bystander's enmity table");
                    }
                    ctx.AssertEqual(30, Enmity.GetEnmityTable(bystander).GetValueOrDefault(unrelated), "enmity from a creature that was not limboed");
                });
            }
            finally
            {
                await DestroyLimboedAsync(ctx, dm.Creature, first, second);
            }
        }

        // Limboed creatures are outside the arena, so destroy them from a live creature's context.
        private static Task DestroyLimboedAsync(EngineTestContext ctx, uint dm, params uint[] creatures)
            => ctx.ExecuteInCreatureContextAsync(dm, () =>
            {
                foreach (var creature in creatures)
                    DestroyObject(creature);
            });

        private static void AssertInLimbo(EngineTestContext ctx, uint creature)
        {
            ctx.Assert(GetIsObjectValid(creature), "limboed creature is still valid");
            ctx.AssertEqual(OBJECT_INVALID, GetArea(creature), "limboed creature's area");
            ctx.Assert(NWNXLib.g_pAppManager.m_pServerExoApp.GetModule().IsObjectInLimbo(creature) != 0, "creature is in the module's limbo list");
        }
    }
}
