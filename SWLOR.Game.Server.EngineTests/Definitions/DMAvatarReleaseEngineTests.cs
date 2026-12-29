using System.Threading.Tasks;
using NWN.Native.API;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class DMAvatarReleaseEngineTests
    {
        private const byte PossessMinor = 0x23;
        private const byte AppearMinor = 0x30;
        private const byte DisappearMinor = 0x31;

        /// <summary>
        /// Toggles the avatar while the DM possesses a creature, ends the possession, and checks that the DM's client is
        /// told the new state. A fade message shows as an expected reply.
        /// </summary>
        [EngineTest("A DM's screen shows their avatar's real state after a release or the creature's death", Category = "DMAvatarRelease", TimeoutSeconds = 60f)]
        public static async Task ReleaseRefreshesTheAvatarFade(EngineTestContext ctx)
        {
            foreach (var dies in new[] { false, true })
            foreach (var manifested in new[] { true, false })
            {
                using var dm = await PlayerAbilityFixture.CreateAsync(ctx, 6f);
                using var privileges = new DungeonMasterPrivileges(ctx, dm.Creature);
                var npc = ctx.SpawnCreature("nw_bandit001", 2f);
                await ctx.DelaySecondsAsync(0.5f);
                var label = $"{(dies ? "death" : "release")}, avatar {(manifested ? "shown" : "hidden")}";

                await ctx.ExecuteInCreatureContextAsync(dm.Creature, () =>
                {
                    DMPresence.SetIsManifested(dm.Creature, !manifested);
                    ctx.Assert(DMPresence.IsAvatarFadeReply(dm.Creature, !manifested), $"{label}: the toggle reaches the avatar's client");
                    DungeonMasterMessage.Send(ctx, dm.Creature, PossessMinor, npc);
                    ctx.Assert(GetIsDMPossessed(npc), $"{label}: the DM possesses the creature");
                    DMPresence.SetIsManifested(npc, manifested);
                    ctx.Assert(!DMPresence.IsAvatarFadeReply(dm.Creature, manifested), $"{label}: no fade is sent while possessing");
                });

                await ctx.ExecuteInCreatureContextAsync(npc, () =>
                {
                    if (dies)
                        ApplyEffectToObject(DurationType.Instant, EffectDeath(), npc);
                    else
                        DungeonMasterMessage.Send(ctx, npc, PossessMinor, OBJECT_INVALID);
                });
                await ctx.WaitUntilAsync(() => !GetIsDMPossessed(npc) && GetIsDM(dm.Creature), 5f, $"{label}: the DM returns to the avatar");
                await ctx.DelaySecondsAsync(0.5f);

                await ctx.ExecuteInCreatureContextAsync(dm.Creature, () =>
                {
                    ctx.AssertEqual(manifested, DMPresence.GetIsManifested(dm.Creature), $"{label}: visible to players");
                    ctx.Assert(DMPresence.IsAvatarFadeReply(dm.Creature, manifested), $"{label}: the DM's client is told the new state");
                });
            }
        }

        [EngineTest("A late client reply does not undo a DM's Appear or Disappear, and native commands still work", Category = "DMAvatarRelease", TimeoutSeconds = 45f)]
        public static async Task LateRepliesAreIgnored(EngineTestContext ctx)
        {
            using var dm = await PlayerAbilityFixture.CreateAsync(ctx, 6f);
            using var privileges = new DungeonMasterPrivileges(ctx, dm.Creature);

            await ctx.ExecuteInCreatureContextAsync(dm.Creature, () =>
            {
                ctx.Assert(DungeonMasterMessage.Send(ctx, dm.Creature, AppearMinor, OBJECT_INVALID), "the DM's own Appear is not skipped");
                ctx.Assert(DMPresence.GetIsManifested(dm.Creature), "the native Appear shows the avatar");
                ctx.Assert(DungeonMasterMessage.Send(ctx, dm.Creature, DisappearMinor, OBJECT_INVALID), "the DM's own Disappear is not skipped");
                ctx.Assert(!DMPresence.GetIsManifested(dm.Creature), "the native Disappear hides the avatar");

                DMPresence.SetIsManifested(dm.Creature, true);
                ctx.Assert(DungeonMasterMessage.Send(ctx, dm.Creature, DisappearMinor, OBJECT_INVALID), "a native Disappear is not skipped while an Appear reply is due");
                DungeonMasterMessage.Send(ctx, dm.Creature, AppearMinor, OBJECT_INVALID);
                ctx.Assert(!DMPresence.GetIsManifested(dm.Creature), "the Appear reply does not undo the native Disappear");
                ctx.Assert(DMPresence.IsAvatarFadeReply(dm.Creature, false), "the DM's client, which now shows the avatar, is told it is hidden");

                DMPresence.SetIsManifested(dm.Creature, true);
                DungeonMasterMessage.Send(ctx, dm.Creature, AppearMinor, OBJECT_INVALID);
                DMPresence.SetIsManifested(dm.Creature, false);
                DungeonMasterMessage.Send(ctx, dm.Creature, AppearMinor, OBJECT_INVALID);
                ctx.Assert(!DMPresence.GetIsManifested(dm.Creature), "a second Appear command arriving after Disappear changes nothing");
                DungeonMasterMessage.Send(ctx, dm.Creature, DisappearMinor, OBJECT_INVALID);
                ctx.Assert(!DMPresence.GetIsManifested(dm.Creature), "the avatar stays hidden");
            });
        }
    }
}
