using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// What the Mimicry witness part keeps and rebuilds across hot reloads (MaintainabilityRefactorCharacterCompanionsSplit.md, "What a hot
    /// reload must recheck"). The scenario spans generations of the build, so it keeps its state on the module and runs in phases, one per
    /// generation like <see cref="HotReloadPlayersEngineTests"/>: the first run leaves a headless player online with a witnessed technique and
    /// an analysis credit on a creature; every run, in the build it ran in, checks that
    /// <list type="bullet">
    /// <item>exactly one <see cref="MimicryWitnessService"/> handler is registered for each of the cache, payout, death and exit events it
    /// listens to, each bound to this build's instance, and the witness sweep of this build is scheduled (its flag is set once, by the boot
    /// handler of this build);</item>
    /// <item>the witness table and the analysis observer table of the build before still hold the kept player's entries for the kept creature
    /// (the carried tables, adopted under this part);</item>
    /// <item>a technique witnessed in this build can still be learned when the creature dies, and an analysis credit is paid once and consumed.</item>
    /// </list>
    /// Reload is off in the normal engine sweep, so there the scenario skips; it runs with <c>scripts/run-hot-reload-check.sh
    /// --engine-filter HotReloadPlayers --reloads 2</c>.
    /// </summary>
    public sealed class HotReloadMimicryWitnessEngineTests
    {
        private const string Prefix = "SWLOR_HRW_";
        private const int ReloadsToVerify = 2;
        private const FeatType Technique = FeatType.SnapRushTechnique;

        // One per loaded build: a run whose token differs from the module's is the first run of a new generation.
        private static readonly string GenerationToken = Guid.NewGuid().ToString("N");

        public HotReloadMimicryWitnessEngineTests(IMimicryWitnessService witness, IMimicryService mimicry, ISkillService skill, IDBService db)
        {
            Witness = witness;
            Mimicry = mimicry;
            Skill = skill;
            DB = db;
        }

        private IMimicryWitnessService Witness { get; }
        private IMimicryService Mimicry { get; }
        private ISkillService Skill { get; }
        private IDBService DB { get; }

        private Dictionary<uint, Dictionary<string, HashSet<FeatType>>> Witnesses =>
            ServiceInternals.Field<IMimicryWitnessService, Dictionary<uint, Dictionary<string, HashSet<FeatType>>>>("_witnesses");

        private Dictionary<uint, HashSet<string>> Observers =>
            ServiceInternals.Field<IMimicryWitnessService, Dictionary<uint, HashSet<string>>>("_analysisObservers");

        [EngineTest("Witnessed techniques and analysis credit survive hot reloads, and learning and observation XP still work", Category = "HotReloadPlayers", TimeoutSeconds = 240f)]
        public async Task WitnessSurvivesReloads(EngineTestContext ctx)
        {
            if (Environment.GetEnvironmentVariable("SWLOR_HOT_RELOAD")?.Trim().ToLowerInvariant() is not ("true" or "1" or "yes"))
                ctx.Skip("Hot reload is off; run scripts/run-hot-reload-check.sh --engine-filter HotReloadPlayers --reloads 2.");

            var module = GetModule();
            if (GetLocalInt(module, Prefix + "PREPARED") == 0)
            {
                await PrepareAsync(ctx);
                ctx.SetResultDetail($"prepared {GetLocalObject(module, Prefix + "CREATURE")} with creature {GetLocalObject(module, Prefix + "NPC")}: reload the server {ReloadsToVerify} times to verify");
                return;
            }

            if (GetLocalString(module, Prefix + "TOKEN") == GenerationToken)
                ctx.Skip("No reload since the last phase of this scenario ran.");

            var creature = GetLocalObject(module, Prefix + "CREATURE");
            var npc = GetLocalObject(module, Prefix + "NPC");
            var playerId = GetLocalString(module, Prefix + "ID");
            ctx.Assert(GetIsObjectValid(creature) && GetIsPC(creature), "the kept player is still online");
            AssertCarried(ctx, npc, playerId);
            AssertHandlers(ctx);
            await VerifyLearning(ctx);
            await VerifyObservation(ctx);

            var verified = GetLocalInt(module, Prefix + "VERIFIED") + 1;
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", verified);
            ctx.SetResultDetail($"verified after reload {verified} of {ReloadsToVerify}; kept creature {(GetIsObjectValid(npc) ? "still exists" : "was removed by the reload, its table entries remain")}");
            if (verified >= ReloadsToVerify)
                Release(ctx);

            await ctx.WaitFrameAsync();
        }

        private async Task PrepareAsync(EngineTestContext ctx)
        {
            var module = GetModule();
            var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var creature = fixture.Creature;
            var npc = OBJECT_INVALID;
            try
            {
                var detail = Mimicry.GetTechniqueDetail(Technique);
                fixture.Update(record =>
                {
                    record.Perks[PerkType.CombatAnalyzer] = 1;
                    record.Skills[SkillType.Mimicry] = new PlayerSkill { Rank = 50 };
                    record.LearnedTechniques.Remove(Technique);
                });

                npc = ctx.SpawnCreature("nw_rat001", 2f);
                await ctx.WaitFrameAsync();
                CombatPoint.AddCombatPoint(creature, npc, SkillType.Mimicry, 3);
                await ctx.ExecuteInCreatureContextAsync(npc, () => Witness.OnCreatureAbilityUsed(npc, detail.MimicrySourceFeat));
                AssertCarried(ctx, npc, fixture.Id);
                AssertHandlers(ctx);
            }
            catch
            {
                // A failed prepare keeps nothing across reloads: the player goes offline here, the context still tracks the
                // player and the creature and cleans them up, and the arena is not retained.
                Witnesses.Remove(npc);
                Observers.Remove(npc);
                fixture.Dispose();
                throw;
            }

            // Only a prepare that succeeded keeps the player, the creature and the arena for the next generation.
            ctx.Untrack(creature);
            ctx.Untrack(npc);
            fixture.KeepAcrossReloads();
            SetLocalInt(module, EngineTest.KeepArenaVariable, 1);

            SetLocalObject(module, Prefix + "CREATURE", creature);
            SetLocalObject(module, Prefix + "NPC", npc);
            SetLocalString(module, Prefix + "ID", fixture.Id);
            SetLocalInt(module, Prefix + "CLIENT", (int)fixture.ClientId);
            SetLocalInt(module, Prefix + "WAS_PLAYER", fixture.WasPlayer);
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", 0);
            SetLocalInt(module, Prefix + "PREPARED", 1);
        }

        /// <summary>The tables of the build before hold the kept player's witnessed technique and analysis credit for the kept creature.</summary>
        private void AssertCarried(EngineTestContext ctx, uint npc, string playerId)
        {
            ctx.Assert(Witnesses.TryGetValue(npc, out var byPlayer) && byPlayer.TryGetValue(playerId, out var witnessed) && witnessed.Contains(Technique),
                "the witness table of this build holds the technique the kept player witnessed");
            ctx.Assert(Observers.TryGetValue(npc, out var observers) && observers.Contains(playerId),
                "the analysis observer table of this build holds the kept player's credit");
        }

        private void AssertHandlers(EngineTestContext ctx)
        {
            AssertOneHandler(ctx, ScriptName.OnModuleCacheAfter, nameof(MimicryWitnessService), Witness);
            AssertOneHandler(ctx, ScriptName.OnCombatPointXPDistribute, nameof(MimicryWitnessService), Witness);
            AssertOneHandler(ctx, ScriptName.OnCreatureDeathAfter, nameof(MimicryWitnessService), Witness);
            AssertOneHandler(ctx, ScriptName.OnModuleExit, nameof(MimicryWitnessService), Witness);
            AssertOneHandler(ctx, ScriptName.OnAreaExit, nameof(MimicryWitnessService), Witness);
            ctx.Assert(ServiceInternals.Field<IMimicryWitnessService, bool>("_witnessSweepScheduled"),
                "the boot handler of this build scheduled its witness sweep");
        }

        private static void AssertOneHandler(EngineTestContext ctx, string script, string service, object instance)
        {
            var own = ServerManager.Scripts.GetActionScripts(script)
                .Where(entry => entry.Name.Contains(service))
                .ToList();
            ctx.AssertEqual(1, own.Count, $"exactly one {service} handler is registered for {script}");
            ctx.Assert(ReferenceEquals(own[0].Action.Target, instance), $"the {script} handler of {service} is bound to this build's instance");
        }

        /// <summary>A technique a player witnesses in this build is learned when the creature dies, through the death handler of this build.</summary>
        private async Task VerifyLearning(EngineTestContext ctx)
        {
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var detail = Mimicry.GetTechniqueDetail(Technique);
            fixture.Update(record =>
            {
                record.Perks[PerkType.CombatAnalyzer] = 1;
                record.Skills[SkillType.Mimicry] = new PlayerSkill { Rank = 50 };
                record.LearnedTechniques.Remove(Technique);
            });

            for (var attempt = 0; attempt < 20 && !DB.Get<Player>(fixture.Id).LearnedTechniques.ContainsKey(Technique); attempt++)
            {
                var npc = ctx.SpawnCreature("nw_rat001", 2f);
                await ctx.WaitFrameAsync();
                ctx.SeedRandom(attempt + 1);
                await ctx.ExecuteInCreatureContextAsync(npc, () =>
                {
                    Witness.OnCreatureAbilityUsed(npc, detail.MimicrySourceFeat);
                    ApplyEffectToObject(DurationType.Instant, EffectDeath(), npc);
                });
                await ctx.WaitUntilAsync(() => !Witnesses.ContainsKey(npc), 5f, "the death event of this build to clear the witness entry");
            }

            ctx.Assert(DB.Get<Player>(fixture.Id).LearnedTechniques.ContainsKey(Technique), "a technique witnessed in this build is learned when the creature dies");
        }

        /// <summary>An analysis credit recorded in this build is paid once at the kill and consumed; without combat points nothing is recorded.</summary>
        private async Task VerifyObservation(EngineTestContext ctx)
        {
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            const int rank = 4;
            fixture.Update(record =>
            {
                record.Perks[PerkType.CombatAnalyzer] = 1;
                record.Skills[SkillType.Mimicry] = new PlayerSkill { Rank = rank };
                record.LearnedTechniques[Technique] = DateTime.UtcNow;
            });
            var detail = Mimicry.GetTechniqueDetail(Technique);

            var bystanderNpc = ctx.SpawnCreature("nw_rat001", 2f);
            await ctx.WaitFrameAsync();
            await ctx.ExecuteInCreatureContextAsync(bystanderNpc, () => Witness.OnCreatureAbilityUsed(bystanderNpc, detail.MimicrySourceFeat));
            ctx.Assert(!Observers.ContainsKey(bystanderNpc), "a player with no combat points on the creature records no analysis credit");
            ctx.Assert(!CombatPoint.HasCombatPoints(fixture.Creature, bystanderNpc), "observation never adds combat points");

            var npc = ctx.SpawnCreature("nw_rat001", 2f);
            await ctx.WaitFrameAsync();
            CombatPoint.AddCombatPoint(fixture.Creature, npc, SkillType.Force, 3);
            await ctx.ExecuteInCreatureContextAsync(npc, () => Witness.OnCreatureAbilityUsed(npc, detail.MimicrySourceFeat));
            ctx.Assert(Observers.TryGetValue(npc, out var credit) && credit.Contains(fixture.Id), "the fighting player's analysis credit is recorded");

            var before = Experience(fixture);
            await ctx.ExecuteInCreatureContextAsync(npc, () => ApplyEffectToObject(DurationType.Instant, EffectDeath(), npc));
            await ctx.WaitUntilAsync(() => !CombatPoint.HasCombatPoints(fixture.Creature, npc), 5f, "the kill payout and cleanup");
            ctx.Assert(!Observers.ContainsKey(npc), "the kill consumes the analysis credit");
            var paid = Witness.CalculateAnalysisXP(0, rank);
            ctx.AssertEqual(paid - (int)(paid * 0.3f), Experience(fixture) - before, "the analysis XP of this build is paid once at the kill, after the normal penalty");
        }

        private int Experience(PlayerAbilityFixture fixture)
        {
            var skill = DB.Get<Player>(fixture.Id).Skills[SkillType.Mimicry];
            return Enumerable.Range(0, skill.Rank).Sum(level => Skill.GetRequiredXP(level)) + skill.XP;
        }

        /// <summary>The last phase: kills the kept creature if it survived the reloads, takes the player offline and lets the runner destroy the arena again.</summary>
        private void Release(EngineTestContext ctx)
        {
            var module = GetModule();
            var creature = GetLocalObject(module, Prefix + "CREATURE");
            var npc = GetLocalObject(module, Prefix + "NPC");
            if (GetIsObjectValid(npc))
                DestroyObject(npc);
            Witnesses.Remove(npc);
            Observers.Remove(npc);

            using (PlayerAbilityFixture.Reattach(creature, (uint)GetLocalInt(module, Prefix + "CLIENT"), GetLocalInt(module, Prefix + "WAS_PLAYER")))
            {
            }

            ctx.Track(creature);
            DeleteLocalObject(module, Prefix + "CREATURE");
            DeleteLocalObject(module, Prefix + "NPC");
            DeleteLocalString(module, Prefix + "ID");
            DeleteLocalString(module, Prefix + "TOKEN");
            foreach (var name in new[] { "CLIENT", "WAS_PLAYER", "VERIFIED", "PREPARED" })
                DeleteLocalInt(module, Prefix + name);
            DeleteLocalInt(module, EngineTest.KeepArenaVariable);
        }
    }
}
