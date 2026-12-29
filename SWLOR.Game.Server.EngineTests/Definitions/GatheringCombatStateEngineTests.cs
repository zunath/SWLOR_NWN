using System;
using System.Reflection;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature.AbilityDefinition.Force;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.ProspectingService;
using SWLOR.Game.Server.Service.ScavengeService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// The engine puts every party member within 30 m in combat when one of them deals damage. A gatherer must only be stopped by a fight
    /// of their own or their companion's, in the harvesting window and in the Search window.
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
            var enemy = await SpawnHeldEnemyAsync(ctx, 6f);
            await WaitUntilCalmAsync(ctx, gatherer.Creature);

            // The engine does not spread combat from a plot creature, and test players are plot.
            SetPlotFlag(fighter.Creature, false);
            await ctx.WaitUntilAsync(() => !GetIsInCombat(gatherer.Creature), 15f, "the engine's combat flag to drop");
            SpreadCombatToParty(fighter.Creature);
            ctx.Assert(GetIsInCombat(gatherer.Creature), "the party member's blow raises the gatherer's combat flag");
            Combat.ApplyDamageTakenEffects(enemy, fighter.Creature, 1);
            AssertGathering(ctx, fighter.Creature, true, "for the party member who damages the enemy");
            AssertGathering(ctx, gatherer.Creature, false, "while a party member fights");

            // Standing near the enemy is not a fight either.
            Enmity.ModifyProximityEnmity(gatherer.Creature, enemy, 1);
            AssertGathering(ctx, gatherer.Creature, false, "while the enemy has only noticed the gatherer");

            Enmity.ModifyEnmity(gatherer.Creature, enemy, 10);
            AssertGathering(ctx, gatherer.Creature, true, "while the enemy holds something against the gatherer");
        }

        [EngineTest("An enemy that left the area does not stop a gatherer", Category = "GatheringCombat", TimeoutSeconds = 60f)]
        public static async Task EnemyInAnotherAreaDoesNotStopGathering(EngineTestContext ctx)
        {
            using var gatherer = await PlayerAbilityFixture.CreateAsync(ctx);
            var enemy = ctx.SpawnCreature(EnemyResref, 6f);
            ctx.MakeHostile(enemy);
            SetAILevel(enemy, AILevel.VeryLow);
            await WaitUntilCalmAsync(ctx, gatherer.Creature);
            Enmity.ModifyEnmity(gatherer.Creature, enemy, 10);
            AssertGathering(ctx, gatherer.Creature, true, "while the enemy is in the area");

            var elsewhere = AnotherArea(ctx);
            AssignCommand(enemy, () =>
            {
                ClearAllActions(true);
                JumpToLocation(Location(elsewhere, GetPosition(enemy), 0f));
            });
            await ctx.WaitUntilAsync(() => GetArea(enemy) == elsewhere, 10f, "the enemy to leave the area");
            ctx.Assert(Enmity.HasNonProximityEnmity(gatherer.Creature, enemy), "the enemy keeps its enmity when it leaves");
            AssertGathering(ctx, gatherer.Creature, false, "once the enemy is in another area");
        }

        [EngineTest("An enemy's attacks stop gathering, also just after it dies", Category = "GatheringCombat", TimeoutSeconds = 90f)]
        public static async Task IncomingAttacksStopGathering(EngineTestContext ctx)
        {
            using var gatherer = await PlayerAbilityFixture.CreateAsync(ctx);
            var player = gatherer.Creature;
            ApplyEffectToObject(DurationType.Temporary, EffectTemporaryHitpoints(5000), player, 3600f);
            await WaitUntilCalmAsync(ctx, player);

            // The gatherer never fights back, so the enemy's attacks alone must make it a fight.
            var enemy = ctx.SpawnCreature(EnemyResref, 2f);
            ctx.MakeHostile(enemy);
            SetAILevel(enemy, AILevel.High);
            await ctx.WaitFrameAsync();
            Enmity.ModifyProximityEnmity(player, enemy, 1);
            await ctx.WaitUntilAsync(() => PersonalCombat.IsInCombat(player), 20f, "the enemy to attack the gatherer");
            ctx.Assert(!Enmity.HasNonProximityEnmity(player, enemy), "the enemy holds nothing but proximity enmity");
            AssertGathering(ctx, player, true, "while an enemy attacks the gatherer");

            // The windows look once a second, so a fight that ends in between must still count.
            AssignCommand(GetModule(), () => ApplyEffectToObject(DurationType.Instant, EffectDeath(), enemy));
            await ctx.WaitUntilAsync(() => !GetIsObjectValid(enemy) || GetIsDead(enemy), 5f, "the enemy to die");
            AssertGathering(ctx, player, true, "right after the enemy dies");

            await ctx.DelaySecondsAsync(8.5f);
            AssertGathering(ctx, player, false, "8 seconds after the last blow");
        }

        [EngineTest("Attacking another player stops the attacker's gathering", Category = "GatheringCombat", TimeoutSeconds = 60f)]
        public static async Task AttackingAPlayerStopsGathering(EngineTestContext ctx)
        {
            using var attacker = await PlayerAbilityFixture.CreateAsync(ctx);
            using var victim = await PlayerAbilityFixture.CreateAsync(ctx, 1.5f);
            MakeEnemies(attacker.Creature, victim.Creature);
            SetPlotFlag(victim.Creature, false);
            ApplyEffectToObject(DurationType.Temporary, EffectTemporaryHitpoints(5000), victim.Creature, 60f);
            ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), victim.Creature, 60f);
            await WaitUntilCalmAsync(ctx, attacker.Creature);

            AssignCommand(attacker.Creature, () => ActionAttack(victim.Creature));
            await ctx.WaitUntilAsync(() => PersonalCombat.IsInCombat(attacker.Creature), 20f, "the attack on the other player");
            AssertGathering(ctx, attacker.Creature, true, "for a player who attacks a player that does not fight back");
            AssertGathering(ctx, victim.Creature, true, "for the player under attack");
        }

        [EngineTest("A companion's fight stops its master's gathering and nobody else's", Category = "GatheringCombat", TimeoutSeconds = 60f)]
        public static async Task CompanionFightStopsItsMasterOnly(EngineTestContext ctx)
        {
            using var master = await PlayerAbilityFixture.CreateAsync(ctx);
            using var other = await PlayerAbilityFixture.CreateAsync(ctx, 2f);
            await JoinPartyAsync(ctx, master.Creature, other.Creature);
            var companion = SpawnCompanion(ctx, 4f);
            AssignCommand(master.Creature, () => AddHenchman(master.Creature, companion));
            await ctx.WaitUntilAsync(() => GetMaster(companion) == master.Creature, 5f, "the companion to join its master");
            await WaitUntilCalmAsync(ctx, master.Creature);

            // A companion attacks what it sees, so the enemy only appears once its master is calm.
            var enemy = await SpawnHeldEnemyAsync(ctx, 5.5f);
            AssignCommand(companion, () => ActionAttack(enemy));
            await ctx.WaitUntilAsync(() => Combat.HasRecentAttackActivity(companion, 1f), 15f, "the companion to attack");
            // The rule needs the engine's flag, so the companion's attack must raise it without help.
            // Each attack also gives the companion enmity, which would be enough by itself. Without it only the recorded blow is left.
            await ctx.WaitUntilAsync(() =>
            {
                ClearEnmity();
                return PersonalCombat.IsInCombat(master.Creature);
            }, 20f, "the companion's recorded blow to put its master in combat");
            ClearEnmity();
            ctx.Assert(!Enmity.HasNonProximityEnmityInSameArea(companion) && !Enmity.HasNonProximityEnmityInSameArea(master.Creature),
                "no enmity is left to stop the master");
            AssertGathering(ctx, master.Creature, true, "while the gatherer's own companion fights");
            AssertGathering(ctx, other.Creature, false, "while a party member's companion fights");

            void ClearEnmity()
            {
                Enmity.RemoveEnmity(companion, enemy);
                Enmity.RemoveEnmity(master.Creature, enemy);
            }
        }

        [EngineTest("Non-proximity enmity against a companion counts as its master's own fight once the combat flag is up, and nobody else's", Category = "GatheringCombat", TimeoutSeconds = 90f)]
        public static async Task CompanionEnmityCountsForItsMasterOnly(EngineTestContext ctx)
        {
            using var master = await PlayerAbilityFixture.CreateAsync(ctx);
            using var other = await PlayerAbilityFixture.CreateAsync(ctx, 2f);
            await JoinPartyAsync(ctx, master.Creature, other.Creature);
            var companion = SpawnCompanion(ctx, 4f);
            // Neither side can act, so no blow is ever recorded.
            ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), companion, 600f);
            var enemy = await SpawnHeldEnemyAsync(ctx, 5.5f);
            AssignCommand(master.Creature, () => AddHenchman(master.Creature, companion));
            await ctx.WaitUntilAsync(() => GetMaster(companion) == master.Creature, 5f, "the companion to join its master");
            await WaitUntilCalmAsync(ctx, master.Creature);

            Enmity.ModifyEnmity(companion, enemy, 10);
            ctx.Assert(!Enmity.HasNonProximityEnmity(master.Creature, enemy), "the enemy holds nothing against the master");
            AssertGathering(ctx, master.Creature, true, "while an enemy is fighting the gatherer's own companion");
            AssertGathering(ctx, other.Creature, false, "while an enemy is fighting a party member's companion");

            // The ordinary death script clears enmity, so take it away. This creature still leaves its master as it dies, so the test
            // shows that the master is free at once, not that the dead check in PersonalCombat is needed.
            SetEventScript(companion, EventScript.Creature_OnDeath, string.Empty);
            await ctx.ExecuteInCreatureContextAsync(enemy, () =>
            {
                ApplyEffectToObject(DurationType.Instant, EffectDeath(), companion);
                ctx.Assert(GetIsDead(companion), "the companion is dead");
                AssertGathering(ctx, master.Creature, false, "once the companion is dead");
            });
        }

        [EngineTest("A missed attack stops gathering", Category = "GatheringCombat", TimeoutSeconds = 60f)]
        public static async Task MissedAttackStopsGathering(EngineTestContext ctx)
        {
            using var attacker = await PlayerAbilityFixture.CreateAsync(ctx);
            using var victim = await PlayerAbilityFixture.CreateAsync(ctx, 1.5f);
            MakeEnemies(attacker.Creature, victim.Creature);
            SetPlotFlag(victim.Creature, false);
            ApplyEffectToObject(DurationType.Temporary, EffectConcealment(100), victim.Creature, 60f);
            ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), victim.Creature, 60f);
            await WaitUntilCalmAsync(ctx, attacker.Creature);
            var hitPoints = GetCurrentHitPoints(victim.Creature);

            AssignCommand(attacker.Creature, () => ActionAttack(victim.Creature));
            await ctx.WaitUntilAsync(() => PersonalCombat.IsInCombat(attacker.Creature), 20f, "the attack on the concealed player");
            ctx.AssertEqual(hitPoints, GetCurrentHitPoints(victim.Creature), "every attack missed");
            AssertGathering(ctx, victim.Creature, true, "for the player whose attacker misses");
        }

        [EngineTest("Hostile abilities count as the player's own fight once the combat flag is up, even without damage", Category = "GatheringCombat", TimeoutSeconds = 90f)]
        public static async Task HostileAbilitiesCountAsOwnFight(EngineTestContext ctx)
        {
            using var caster = await PlayerAbilityFixture.CreateAsync(ctx);
            using var statusTarget = await PlayerAbilityFixture.CreateAsync(ctx, 2f);
            using var impactTarget = await PlayerAbilityFixture.CreateAsync(ctx, 4f);
            using var directTarget = await PlayerAbilityFixture.CreateAsync(ctx, 6f);
            foreach (var target in new[] { statusTarget.Creature, impactTarget.Creature, directTarget.Creature })
            {
                MakeEnemies(caster.Creature, target);
                await WaitUntilCalmAsync(ctx, target);
            }

            // Each target is asked before any damage event can run, so only the ability itself can have counted.
            // AssertGathering raises the combat flag, so this does not show that the abilities raise it.
            await ctx.ExecuteInCreatureContextAsync(caster.Creature, () =>
            {
                StatusEffect.ApplyStatusEffect(caster.Creature, statusTarget.Creature, typeof(ExposedStatusEffect), 6f, CombatDamageType.Physical);
                AssertGathering(ctx, statusTarget.Creature, true, "for the target of an ability that only applies a status");

                Combat.SetAbilityHitResolutionOverride(false);
                try
                {
                    Ability.ApplyCombatImpact(caster.Creature, impactTarget.Creature, GetLocation(impactTarget.Creature), SkillType.Force, 1, 0, null, false,
                        playImpactAnimation: false);
                }
                finally
                {
                    Combat.SetAbilityHitResolutionOverride(null);
                }
                AssertGathering(ctx, impactTarget.Creature, true, "for the target of an ability that misses");

                Ability.ApplyHostileCombatImpact(caster.Creature, directTarget.Creature, SkillType.Force, 0, CombatDamageType.Force);
                AssertGathering(ctx, directTarget.Creature, true, "for the target of a direct impact without damage");
            });
            AssertGathering(ctx, caster.Creature, true, "for the caster");
        }

        [EngineTest("A resisted Mind Trick or Cloud Mind counts as the player's own fight once the combat flag is up", Category = "GatheringCombat", TimeoutSeconds = 90f)]
        public static async Task ResistedMindAbilitiesCountAsOwnFight(EngineTestContext ctx)
        {
            using var caster = await PlayerAbilityFixture.CreateAsync(ctx);
            CreaturePlugin.SetRawAbilityScore(caster.Creature, AbilityType.Willpower, 8);
            foreach (var feat in new[] { FeatType.MindTrick1, FeatType.CloudMind1 })
            {
                using var target = await PlayerAbilityFixture.CreateAsync(ctx, 3f);
                CreaturePlugin.SetRawAbilityScore(target.Creature, AbilityType.Willpower, 100);
                MakeEnemies(caster.Creature, target.Creature);
                await WaitUntilCalmAsync(ctx, target.Creature);
                var duration = typeof(MindTrickAbilityDefinition).GetMethod("CalculateMindTrickDuration", BindingFlags.NonPublic | BindingFlags.Static)!
                    .Invoke(null, new object[] { caster.Creature, target.Creature });
                ctx.AssertEqual(0, (int)duration!, "the Willpower contest alone resists the ability");

                await ctx.ExecuteInCreatureContextAsync(caster.Creature, () =>
                    Ability.GetAbilityDetail(feat).ImpactAction(caster.Creature, target.Creature, 1, GetLocation(target.Creature)));
                ctx.Assert(!StatusEffect.HasStatusEffect<ConfusionStatusEffect>(target.Creature) &&
                           !StatusEffect.HasStatusEffect<CloudedMindStatusEffect>(target.Creature), $"the target resists {feat}");
                // AssertGathering raises the combat flag. A resisted cast is not shown to raise it, or to stop gathering alone.
                AssertGathering(ctx, target.Creature, true, $"for the target that resists {feat}");
            }
        }

        [EngineTest("The penalty a status renews on each tick does not stop gathering", Category = "GatheringCombat", TimeoutSeconds = 90f)]
        public static async Task StatusTicksWithoutDamageDoNotStopGathering(EngineTestContext ctx)
        {
            using var caster = await PlayerAbilityFixture.CreateAsync(ctx);
            using var target = await PlayerAbilityFixture.CreateAsync(ctx, 2f);
            MakeEnemies(caster.Creature, target.Creature);
            ApplyEffectToObject(DurationType.Temporary, EffectDamageImmunityIncrease(DamageType.Cold, 100), target.Creature, 60f);
            await WaitUntilCalmAsync(ctx, target.Creature);
            var hitPoints = GetCurrentHitPoints(target.Creature);

            StatusEffect.ApplyStatusEffect(caster.Creature, target.Creature, typeof(FreezingStatusEffect), 30f);
            AssertGathering(ctx, target.Creature, true, "when Freezing is applied");

            // The first tick comes after 6 seconds. Three seconds later the application is too old to count, the tick is not.
            await ctx.WaitUntilAsync(() => StatusEffect.HasStatusEffect<FreezingMightPenaltyStatusEffect>(target.Creature), 15f, "the first Freezing tick");
            await ctx.DelaySecondsAsync(3f);
            ctx.AssertEqual(hitPoints, GetCurrentHitPoints(target.Creature), "the tick dealt no damage");
            AssertGathering(ctx, target.Creature, false, "for the target after a tick without damage");
            AssertGathering(ctx, caster.Creature, false, "for the caster after a tick without damage");
        }

        [EngineTest("A blow in an area the player left does not hide the fight they are in", Category = "GatheringCombat", TimeoutSeconds = 60f)]
        public static async Task BlowElsewhereKeepsTheCurrentFight(EngineTestContext ctx)
        {
            using var player = await PlayerAbilityFixture.CreateAsync(ctx);
            var here = await SpawnHeldEnemyAsync(ctx, 5f);
            var elsewhere = CreateObject(ObjectType.Creature, EnemyResref, Location(AnotherArea(ctx), GetPosition(here), 0f));
            try
            {
                ctx.Assert(GetIsObjectValid(elsewhere) && GetIsObjectValid(GetArea(elsewhere)), "the remote enemy exists");
                ctx.Assert(GetArea(elsewhere) != GetArea(player.Creature), "the remote enemy is in another area");
                await WaitUntilCalmAsync(ctx, player.Creature);
                PersonalCombat.Record(player.Creature, elsewhere);
                AssertGathering(ctx, player.Creature, false, "after a blow in another area only");

                PersonalCombat.Record(player.Creature, here);
                PersonalCombat.Record(player.Creature, elsewhere);
                AssertGathering(ctx, player.Creature, true, "after a blow here and then one in another area");
            }
            finally
            {
                DestroyObject(elsewhere);
            }
        }

        private static void MakeEnemies(uint first, uint second)
        {
            SetPCDislike(first, second);
            SetPCDislike(second, first);
        }

        private static uint AnotherArea(EngineTestContext ctx)
        {
            var area = GetFirstArea();
            while (area == ctx.Arena)
                area = GetNextArea();
            return area;
        }

        private static async Task WaitUntilCalmAsync(EngineTestContext ctx, uint player)
        {
            await ctx.WaitUntilAsync(() => !GetIsInCombat(player), 15f, "the player to start out of combat");
            AssertGathering(ctx, player, false, "before the fight");
            // That check raised the flag itself, so let it drop: only the fight under test may raise it again.
            await ctx.WaitUntilAsync(() => !GetIsInCombat(player), 15f, "the player to be calm before the fight");
        }

        /// <summary>
        /// Raises the engine's combat flag, as a party member's fight nearby does, and asks both windows. It shows whose fight counts,
        /// not what raises the flag.
        /// </summary>
        private static void AssertGathering(EngineTestContext ctx, uint player, bool expected, string when)
        {
            SpreadCombatToParty(player);
            ctx.Assert(GetIsInCombat(player), $"the engine's combat flag is up {when}");
            ctx.AssertEqual(expected, NwnProspectingWorld.Instance.GetPlayerState(player, OBJECT_INVALID).IsInCombat, $"harvesting is stopped {when}");
            ctx.AssertEqual(expected, NwnScavengeWorld.Instance.GetPlayerState(player, OBJECT_INVALID).IsInCombat, $"searching is stopped {when}");
        }

        /// <summary>The call the engine makes for a creature whenever it deals damage, such as each hit of a Devices beacon.</summary>
        private static void SpreadCombatToParty(uint creature) =>
            global::NWN.Native.API.NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(creature).AsNWSCreature().BroadcastCombatStateToParty();

        private static uint SpawnCompanion(EngineTestContext ctx, float xOffset)
        {
            var companion = ctx.SpawnCreature("civilian", xOffset);
            // The blueprint is a plot creature: it cannot die, and the engine keeps its fights from its party. Beasts and droids are not.
            SetPlotFlag(companion, false);
            return companion;
        }

        private static async Task<uint> SpawnHeldEnemyAsync(EngineTestContext ctx, float xOffset)
        {
            var enemy = ctx.SpawnCreature(EnemyResref, xOffset);
            ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), enemy, 600f);
            ApplyEffectToObject(DurationType.Temporary, EffectTemporaryHitpoints(5000), enemy, 600f);
            ctx.MakeHostile(enemy);
            await ctx.WaitFrameAsync();
            return enemy;
        }

        private static async Task JoinPartyAsync(EngineTestContext ctx, uint leader, uint member)
        {
            await ctx.ExecuteInCreatureContextAsync(member, () => AddToParty(member, leader));
            await ctx.WaitUntilAsync(() => GetFactionLeader(member) == leader, 5f, "the player to join the party");
            // Accepting an invitation fills the Party caches; a script-driven join skips that handler.
            await ctx.ExecuteInCreatureContextAsync(member, () =>
                typeof(Party).GetMethod("AddToParty", BindingFlags.NonPublic | BindingFlags.Static)!
                    .Invoke(null, new object[] { leader, member }));
        }
    }
}
