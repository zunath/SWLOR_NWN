using System;
using System.Reflection;
using System.Threading.Tasks;
using NWN.Native.API;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Service.ProspectingService;
using SWLOR.Game.Server.Service.ScavengeService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// The engine puts every party member within 30 m in combat when one of them deals damage. A gatherer must only be stopped by a fight
    /// of their own, in the harvesting window and in the Search window.
    /// </summary>
    public static class GatheringCombatStateEngineTests
    {
        private const string EnemyResref = "nw_bandit001";

        [EngineTest("A party member's fight does not stop a gatherer", Category = "GatheringCombat", TimeoutSeconds = 60f)]
        public static async Task PartyFightDoesNotStopGathering(EngineTestContext ctx)
        {
            using var gatherer = await PlayerAbilityFixture.CreateAsync(ctx);
            using var fighter = await PlayerAbilityFixture.CreateAsync(ctx, 2f);
            await JoinPartyAsync(ctx, fighter.Creature, gatherer.Creature);
            // The engine does not spread combat from a plot creature.
            SetPlotFlag(fighter.Creature, false);
            var enemy = await SpawnHeldEnemyAsync(ctx);
            await ctx.WaitUntilAsync(() => !GetIsInCombat(gatherer.Creature), 15f, "the gatherer to start out of combat");

            Enmity.ModifyEnmity(fighter.Creature, enemy, 10);
            SpreadCombatToParty(fighter.Creature);
            AssertGathering(ctx, gatherer.Creature, false, "while a party member fights");
            ctx.Assert(Combat.IsPersonallyInCombat(fighter.Creature), "the party member is in the fight");

            // Standing near the enemy is not a fight either, as long as the enemy is after someone else.
            Enmity.ModifyProximityEnmity(gatherer.Creature, enemy, 1);
            AssertGathering(ctx, gatherer.Creature, false, "while an enemy that is after the party member has noticed the gatherer");
        }

        [EngineTest("A gatherer's own fight stops gathering until the enemy is dead", Category = "GatheringCombat", TimeoutSeconds = 90f)]
        public static async Task OwnFightStopsGathering(EngineTestContext ctx)
        {
            using var gatherer = await PlayerAbilityFixture.CreateAsync(ctx);
            var player = gatherer.Creature;
            ApplyEffectToObject(DurationType.Temporary, EffectTemporaryHitpoints(5000), player, 3600f);
            await ctx.WaitUntilAsync(() => !GetIsInCombat(player), 15f, "the gatherer to start out of combat");

            // The enemy only noticed the gatherer, who never fights back: its attacks alone make it a fight.
            var enemy = ctx.SpawnCreature(EnemyResref, 2f);
            ctx.MakeHostile(enemy);
            SetAILevel(enemy, AILevel.High);
            await ctx.WaitFrameAsync();
            Enmity.ModifyProximityEnmity(player, enemy, 1);
            await ctx.WaitUntilAsync(() => GetIsInCombat(player), 20f, "the enemy to attack the gatherer");
            AssertGathering(ctx, player, true, "while an enemy attacks the gatherer");

            AssignCommand(GetModule(), () => ApplyEffectToObject(DurationType.Instant, EffectDeath(), enemy));
            await ctx.WaitUntilAsync(() => !GetIsObjectValid(enemy) || GetIsDead(enemy), 5f, "the enemy to die");
            await ctx.WaitFrameAsync();
            ctx.Assert(GetIsInCombat(player), "the engine's combat flag outlasts the enemy");
            AssertGathering(ctx, player, false, "once the only enemy is dead");
        }

        private static void AssertGathering(EngineTestContext ctx, uint player, bool expected, string when)
        {
            ctx.Assert(GetIsInCombat(player), $"the engine's combat flag is up {when}");
            ctx.AssertEqual(expected, NwnProspectingWorld.Instance.GetPlayerState(player, OBJECT_INVALID).IsInCombat, $"harvesting is stopped {when}");
            ctx.AssertEqual(expected, NwnScavengeWorld.Instance.GetPlayerState(player, OBJECT_INVALID).IsInCombat, $"searching is stopped {when}");
        }

        /// <summary>The call the engine makes for a creature whenever it deals damage, such as each hit of a Devices beacon.</summary>
        private static void SpreadCombatToParty(uint creature) =>
            NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(creature).AsNWSCreature().BroadcastCombatStateToParty();

        private static async Task<uint> SpawnHeldEnemyAsync(EngineTestContext ctx)
        {
            var enemy = ctx.SpawnCreature(EnemyResref, 6f);
            ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), enemy, 600f);
            ctx.MakeHostile(enemy);
            await ctx.WaitFrameAsync();
            return enemy;
        }

        private static async Task JoinPartyAsync(EngineTestContext ctx, uint leader, uint member)
        {
            await ctx.ExecuteInCreatureContextAsync(member, () => AddToParty(member, leader));
            await ctx.WaitUntilAsync(() => GetFactionLeader(member) == leader, 5f, "the gatherer to join the party");
            // Accepting an invitation fills the Party caches; a script-driven join skips that handler.
            await ctx.ExecuteInCreatureContextAsync(member, () =>
                typeof(Party).GetMethod("AddToParty", BindingFlags.NonPublic | BindingFlags.Static)!
                    .Invoke(null, new object[] { leader, member }));
        }
    }
}
