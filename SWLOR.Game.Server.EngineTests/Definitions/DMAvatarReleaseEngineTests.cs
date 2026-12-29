using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// The toolbar cannot change the avatar on the DM's own screen while they possess a creature, so their client must
    /// be told the avatar's state whenever they return to it, however the possession ends.
    /// </summary>
    public static class DMAvatarReleaseEngineTests
    {
        private const byte PossessMinor = 0x23;
        private const byte PossessFullPowerMinor = 0x29;

        [EngineTest("Releasing a creature tells the DM's client the avatar's state", Category = "DMAvatarRelease", TimeoutSeconds = 60f)]
        public static Task ReleaseTellsTheClient(EngineTestContext ctx) => RunAllAsync(ctx, false);

        [EngineTest("A possessed creature's death tells the DM's client the avatar's state", Category = "DMAvatarRelease", TimeoutSeconds = 60f)]
        public static Task DeathTellsTheClient(EngineTestContext ctx) => RunAllAsync(ctx, true);

        [EngineTest("Moving straight to another creature tells the DM's client nothing until the avatar returns", Category = "DMAvatarRelease", TimeoutSeconds = 60f)]
        public static async Task NestedPossessionTellsTheClientOnce(EngineTestContext ctx)
        {
            using var dm = await PlayerAbilityFixture.CreateAsync(ctx, 6f);
            using var privileges = new DungeonMasterPrivileges(ctx, dm.Creature);
            using var fades = new DMFadeMessageRecorder(dm.Creature);
            var first = ctx.SpawnCreature("nw_bandit001", 2f);
            var second = ctx.SpawnCreature("nw_bandit001", -2f);
            await ctx.DelaySecondsAsync(0.5f);

            await ctx.ExecuteInCreatureContextAsync(dm.Creature, () =>
            {
                DungeonMasterMessage.Send(ctx, dm.Creature, PossessMinor, first);
                DMPresence.SetIsManifested(first, true);
                fades.Take();
                DungeonMasterMessage.Send(ctx, first, PossessMinor, second);
                ctx.Assert(GetIsDMPossessed(second) && !GetIsDMPossessed(first), "the DM moves to the second creature");
            });
            await ctx.DelaySecondsAsync(0.5f);
            ctx.AssertEqual(0, fades.Take().Length, "messages sent while a creature is still possessed");

            await ctx.ExecuteInCreatureContextAsync(second, () =>
                ApplyEffectToObject(DurationType.Instant, EffectDeath(), second));
            await AssertToldAsync(ctx, dm.Creature, fades, true, "second creature's death");
        }

        private static async Task RunAllAsync(EngineTestContext ctx, bool dies)
        {
            foreach (var minor in new[] { PossessMinor, PossessFullPowerMinor })
            foreach (var manifested in new[] { true, false })
            {
                using var dm = await PlayerAbilityFixture.CreateAsync(ctx, 6f);
                using var privileges = new DungeonMasterPrivileges(ctx, dm.Creature);
                using var fades = new DMFadeMessageRecorder(dm.Creature);
                var npc = ctx.SpawnCreature("nw_bandit001", 2f);
                await ctx.DelaySecondsAsync(0.5f);
                var label = $"{(minor == PossessMinor ? "possess" : "full power")}, {(dies ? "death" : "release")}, avatar {(manifested ? "shown" : "hidden")}";

                await ctx.ExecuteInCreatureContextAsync(dm.Creature, () =>
                {
                    DMPresence.SetIsManifested(dm.Creature, !manifested);
                    DungeonMasterMessage.Send(ctx, dm.Creature, minor, npc);
                    ctx.Assert(GetIsDMPossessed(npc), $"{label}: the DM possesses the creature");
                    fades.Take();
                    DMPresence.SetIsManifested(npc, manifested);
                });
                await ctx.DelaySecondsAsync(0.5f);
                ctx.AssertEqual(0, fades.Take().Length, $"{label}: messages sent while possessing");

                await ctx.ExecuteInCreatureContextAsync(npc, () =>
                {
                    if (dies)
                        ApplyEffectToObject(DurationType.Instant, EffectDeath(), npc);
                    else
                        DungeonMasterMessage.Send(ctx, npc, minor, OBJECT_INVALID);
                });
                await AssertToldAsync(ctx, dm.Creature, fades, manifested, label);
            }
        }

        private static async Task AssertToldAsync(EngineTestContext ctx, uint dm, DMFadeMessageRecorder fades, bool manifested, string label)
        {
            await ctx.WaitUntilAsync(() => GetIsDM(dm), 5f, $"{label}: the DM returns to the avatar");
            await ctx.DelaySecondsAsync(0.5f);
            ctx.AssertEqual(manifested, DMPresence.GetIsManifested(dm), $"{label}: visible to players");
            ctx.AssertEqual((true, manifested).ToString(), string.Join(",", fades.Take()), $"{label}: logged in and visible states sent to the DM's client");
        }
    }
}
