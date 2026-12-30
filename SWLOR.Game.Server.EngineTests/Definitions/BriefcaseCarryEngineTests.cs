using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.Game.Server.Service.PerformanceService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.NWN.API.NWScript.Enum;
using NWNXLib = NWN.Native.API.NWNXLib;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class BriefcaseCarryEngineTests
    {
        private const string Category = "BriefcaseCarry";
        private const string Briefcase = "night_briefcase1";
        private const string Lantern = "night_lantern001";
        private const string Microphone = "night_microplain";

        [EngineTest("A briefcase lowers the torch arm and a lantern raises it again", Category = Category, TimeoutSeconds = 90f)]
        public static async Task HoldFollowsTheHeldItem(EngineTestContext ctx)
        {
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var player = fixture.Creature;

            var lantern = await ctx.EquipItemAsync(player, Lantern, InventorySlot.LeftHand);
            await ctx.WaitFrameAsync();
            AssertNative(ctx, player, "A lantern keeps the native torch hold");

            await Unequip(ctx, player, lantern);
            var briefcase = await ctx.EquipItemAsync(player, Briefcase, InventorySlot.LeftHand);
            await ctx.WaitFrameAsync();
            AssertCarried(ctx, player, "A briefcase carries the arm at the side");

            await ctx.EquipItemAsync(player, "nw_wswls001", InventorySlot.RightHand);
            await ctx.WaitFrameAsync();
            AssertCarried(ctx, player, "A weapon in the other hand changes nothing");

            await Unequip(ctx, player, briefcase);
            AssertNative(ctx, player, "An empty hand leaves no mapping behind");

            await ctx.EquipItemAsync(player, Lantern, InventorySlot.LeftHand);
            await ctx.WaitFrameAsync();
            AssertNative(ctx, player, "A lantern after a briefcase has the native torch hold");
        }

        [EngineTest("Login gives a held briefcase its carry and clears a stale one", Category = Category, TimeoutSeconds = 90f)]
        public static async Task LoginMatchesTheHeldItem(EngineTestContext ctx)
        {
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var player = fixture.Creature;

            var briefcase = await ctx.EquipItemAsync(player, Briefcase, InventorySlot.LeftHand);
            await ctx.ExecuteInCreatureContextAsync(player, () =>
            {
                // Characters who already hold a briefcase were saved without the mapping.
                foreach (var (source, _) in BriefcaseCarry.Pairs)
                    ReplaceObjectAnimation(player, source);
                SavedAnimationMappings.RestoreOnLogin(player);
                AssertCarried(ctx, player, "A briefcase held before the change is carried at the side");
                SavedAnimationMappings.RestoreOnLogin(player);
                AssertCarried(ctx, player, "A saved mapping survives the next login");
            });

            await Unequip(ctx, player, briefcase);
            await ctx.EquipItemAsync(player, Lantern, InventorySlot.LeftHand);
            await ctx.ExecuteInCreatureContextAsync(player, () =>
            {
                foreach (var (source, replacement) in BriefcaseCarry.Pairs)
                    ReplaceObjectAnimation(player, source, replacement);
                SavedAnimationMappings.RestoreOnLogin(player);
                AssertNative(ctx, player, "A stale mapping does not lower a lantern");
            });
        }

        [EngineTest("Animations, death and singing leave the briefcase carry in place", Category = Category, TimeoutSeconds = 90f)]
        public static async Task OtherAnimationsKeepTheCarry(EngineTestContext ctx)
        {
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var player = fixture.Creature;

            // A song lifts the same layer; putting the microphone away for a briefcase ends the song's claim on it.
            var microphone = await ctx.EquipItemAsync(player, Microphone, InventorySlot.LeftHand);
            await ctx.ExecuteInCreatureContextAsync(player, () =>
                NamedAnimation.Play(player, AuthoredAnimation.VocalsLoop, 1f, holdMode: NamedAnimationHold.LiftTorchInPlace));
            ctx.AssertEqual(NamedAnimationPlayback.NoHoldName, Read(player).GetValueOrDefault(NamedAnimationPlayback.TorchHoldSource),
                "The song lifts the microphone's hold");
            await Unequip(ctx, player, microphone);
            await ctx.EquipItemAsync(player, Briefcase, InventorySlot.LeftHand);
            // Outlasts the song's own scheduled ends.
            await ctx.DelaySecondsAsync(3f);
            AssertCarried(ctx, player, "The ended song leaves the briefcase alone");

            await ctx.ExecuteInCreatureContextAsync(player, () => NamedAnimation.Play(player, AuthoredAnimation.Dance, 1f));
            await ctx.DelaySecondsAsync(3f);
            AssertCarried(ctx, player, "An ability or emote clip keeps the carry");

            await ctx.ExecuteInCreatureContextAsync(player, () => NamedAnimation.ClearOnDeath(player));
            AssertCarried(ctx, player, "Death keeps the carry");
        }

        [EngineTest("A singer who swaps the microphone for a briefcase carries it at the side", Category = Category, TimeoutSeconds = 90f)]
        public static async Task SwapDuringASongKeepsTheCarry(EngineTestContext ctx)
        {
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var player = fixture.Creature;
            try
            {
                fixture.Update(record => record.Perks[PerkType.PlayInstrument] = 1);
                var microphone = await ctx.EquipItemAsync(player, Microphone, InventorySlot.LeftHand);
                await ctx.ExecuteInCreatureContextAsync(player, () => Performance.TogglePlayInstrument(player, 1));
                await ctx.WaitUntilAsync(() => Performance.TryGetSession(player, out _), 8f, "the song to start");
                Performance.TryGetSession(player, out var session);

                // Holds back the beat that would end the performance, so every clip below comes before it.
                session.BeatSchedule.Dispose();
                await Unequip(ctx, player, microphone);
                await ctx.EquipItemAsync(player, Briefcase, InventorySlot.LeftHand);
                await ctx.WaitFrameAsync();
                ctx.Assert(Performance.TryGetSession(player, out _), "The performance is still waiting for its next beat");
                AssertCarried(ctx, player, "The briefcase is carried at the side after the swap");

                // The opening clip hands over to the vocals loop when it ends.
                await ctx.DelaySecondsAsync(PerformanceAnimations.GetOpeningClip(session.Kind, session.InstrumentFamily).Duration + 1f);
                AssertCarried(ctx, player, "The end of the opening clip leaves the briefcase alone");

                // The Stop button still works before that beat. A bow would hold the case like the microphone.
                await ctx.ExecuteInCreatureContextAsync(player, () =>
                {
                    ctx.AssertEqual(ActionType.Invalid, GetCurrentAction(player), "The singer stands idle, ready to bow");
                    Performance.EndPerformance(player, PerformanceEndReason.Stopped);
                    AssertCarried(ctx, player, "Stopping leaves the briefcase alone");
                });
                await ctx.DelaySecondsAsync(AuthoredAnimation.PerformanceBow.Duration + 2f);
                AssertCarried(ctx, player, "The end of the performance leaves the briefcase alone");
            }
            finally
            {
                if (Performance.TryGetSession(player, out _))
                    Performance.EndPerformance(player, PerformanceEndReason.Invalid);
            }
        }

        private static async Task Unequip(EngineTestContext ctx, uint creature, uint item)
        {
            await ctx.ExecuteInCreatureContextAsync(creature, () => { ClearAllActions(); ActionUnequipItem(item); });
            await ctx.WaitUntilAsync(() => GetItemInSlot(InventorySlot.LeftHand, creature) != item, 5f, "the unequip");
            await ctx.WaitFrameAsync();
        }

        private static void AssertCarried(EngineTestContext ctx, uint creature, string message)
        {
            var mappings = Read(creature);
            ctx.Assert(BriefcaseCarry.Pairs.All(pair => mappings.GetValueOrDefault(pair.Source) == pair.Replacement), message);
        }

        private static void AssertNative(EngineTestContext ctx, uint creature, string message)
        {
            var mappings = Read(creature);
            ctx.Assert(!BriefcaseCarry.Pairs.Any(pair => mappings.ContainsKey(pair.Source)), message);
        }

        private static Dictionary<string, string> Read(uint creature) =>
            WeaponAttackAnimation.ReadAnimationReplacements(
                NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(creature).AsNWSObject());
    }
}
