using System.Globalization;
using System.Threading.Tasks;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// What the revive history keeps across hot reloads (MaintainabilityRefactorHotReload.md). The scenario spans
    /// generations of the build, so it keeps its state on the module and runs in phases, one per generation like
    /// <see cref="HotReloadPlayersEngineTests"/>: the first run leaves a headless player online beside a caster and an enemy, records the
    /// player's death and a mid-fight revive through <see cref="ReviveRulesService"/>, and checks that the next revive is refused; every later run,
    /// in the build it ran in, checks that
    /// <list type="bullet">
    /// <item>the revive history resolved from the container is this build's <see cref="ReviveHistoryService"/> (the type of this build's
    /// assembly, not the build before);</item>
    /// <item>its two carried dictionaries, adopted from the build before under the moved type, still hold the death time and the mid-fight
    /// revive time recorded before the reload, to the tick;</item>
    /// <item>a second mid-fight revive of the same player is still refused with the lockout message (the five minutes of the lockout can lapse
    /// on a slow machine, then it is allowed), and the build records a fresh revive for the build after it to adopt.</item>
    /// </list>
    /// Reload is off in the normal engine sweep, so there the scenario skips; it runs with <c>scripts/run-hot-reload-check.sh
    /// --engine-filter HotReloadPlayers --reloads 2</c>.
    /// </summary>
    public sealed class HotReloadReviveHistoryEngineTests
    {
        private const string Prefix = "SWLOR_HRR_";
        private const int ReloadsToVerify = 2;

        // One per loaded build: a run whose token differs from the module's is the first run of a new generation.
        private static readonly string GenerationToken = Guid.NewGuid().ToString("N");

        public HotReloadReviveHistoryEngineTests(IReviveHistoryService history)
        {
            History = history;
        }

        private IReviveHistoryService History { get; }

        [EngineTest("A mid-fight lockout and a death time recorded before a hot reload still apply after it", Category = "HotReloadPlayers",
            TimeoutSeconds = 120f)]
        public async Task LockoutSurvivesReloads(EngineTestContext ctx)
        {
            if (Environment.GetEnvironmentVariable("SWLOR_HOT_RELOAD")?.Trim().ToLowerInvariant() is not ("true" or "1" or "yes"))
                ctx.Skip("Hot reload is off; run scripts/run-hot-reload-check.sh --engine-filter HotReloadPlayers --reloads 2.");

            var module = GetModule();
            if (GetLocalInt(module, Prefix + "PREPARED") == 0)
            {
                await PrepareAsync(ctx);
                ctx.SetResultDetail($"prepared {GetLocalObject(module, Prefix + "BODY")}: reload the server {ReloadsToVerify} times to verify");
                return;
            }

            if (GetLocalString(module, Prefix + "TOKEN") == GenerationToken)
                ctx.Skip("No reload since the last phase of this scenario ran.");

            var lockoutActive = Verify(ctx);
            var verified = GetLocalInt(module, Prefix + "VERIFIED") + 1;
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", verified);
            ctx.SetResultDetail($"verified after reload {verified} of {ReloadsToVerify}; the lockout {(lockoutActive ? "still refuses" : "has lapsed after 5 minutes and allows")} a mid-fight revive");
            if (verified >= ReloadsToVerify)
                Release(ctx);

            await ctx.WaitFrameAsync();
        }

        private async Task PrepareAsync(EngineTestContext ctx)
        {
            var module = GetModule();
            var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var body = fixture.Creature;
            var caster = ctx.SpawnCreature("nw_bandit001", 3f);
            var enemy = ctx.SpawnCreature("nw_rat001", -3f);
            ctx.MakeHostile(enemy);
            SetAILevel(caster, AILevel.VeryLow);
            SetAILevel(enemy, AILevel.VeryLow);
            await ctx.WaitFrameAsync();

            ctx.AssertEqual(string.Empty, ReviveRules.ValidateResuscitation(caster, body), "no revive has been recorded yet");
            ReviveRules.RecordPlayerDeath(body, enemy);
            ReviveRules.RecordResuscitation(caster, body);
            ctx.AssertEqual(ReviveRulesService.MidFightLockoutMessage, ReviveRules.ValidateResuscitation(caster, body),
                "a second mid-fight revive is refused right after the first");

            var id = GetObjectUUID(body);
            var history = History;
            ctx.Assert(history.GetDeathTime(id) != null && history.GetLastMidFightRevive(id) != null, "both times are recorded");

            ctx.Untrack(body);
            ctx.Untrack(caster);
            ctx.Untrack(enemy);
            fixture.KeepAcrossReloads();
            SetLocalInt(module, EngineTest.KeepArenaVariable, 1);

            SetLocalObject(module, Prefix + "BODY", body);
            SetLocalObject(module, Prefix + "CASTER", caster);
            SetLocalObject(module, Prefix + "ENEMY", enemy);
            SetLocalString(module, Prefix + "ID", id);
            SetLocalString(module, Prefix + "DEATH", history.GetDeathTime(id)!.Value.Ticks.ToString(CultureInfo.InvariantCulture));
            SetLocalString(module, Prefix + "REVIVE", history.GetLastMidFightRevive(id)!.Value.Ticks.ToString(CultureInfo.InvariantCulture));
            SetLocalInt(module, Prefix + "CLIENT", (int)fixture.ClientId);
            SetLocalInt(module, Prefix + "WAS_PLAYER", fixture.WasPlayer);
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", 0);
            SetLocalInt(module, Prefix + "PREPARED", 1);
        }

        private bool Verify(EngineTestContext ctx)
        {
            var module = GetModule();
            var body = GetLocalObject(module, Prefix + "BODY");
            var caster = GetLocalObject(module, Prefix + "CASTER");
            var id = GetLocalString(module, Prefix + "ID");
            ctx.Assert(GetIsObjectValid(body) && GetIsPC(body), "the kept player is still online");

            var history = History;
            ctx.Assert(history.GetType() == typeof(ReviveHistoryService),
                "the revive history of the container is this build's service type, not the build before's");
            ctx.AssertEqual(typeof(ReviveHistoryService).Assembly, history.GetType().Assembly, "the service comes from this build's assembly");

            var deaths = ServiceInternals.Field<IReviveHistoryService, System.Collections.Generic.Dictionary<string, DateTime>>("_deathAt");
            var revives = ServiceInternals.Field<IReviveHistoryService, System.Collections.Generic.Dictionary<string, DateTime>>("_lastMidFightReviveAt");
            ctx.Assert(deaths.ContainsKey(id), "the carried death table holds the player's death");
            ctx.Assert(revives.ContainsKey(id), "the carried mid-fight revive table holds the player's revive");
            ctx.AssertEqual(GetLocalString(module, Prefix + "DEATH"), deaths[id].Ticks.ToString(CultureInfo.InvariantCulture),
                "the death time is the one recorded before the reload");
            ctx.AssertEqual(GetLocalString(module, Prefix + "REVIVE"), revives[id].Ticks.ToString(CultureInfo.InvariantCulture),
                "the mid-fight revive time is the one recorded before the reload");

            // The lockout lasts five minutes of real time and a reload can take minutes on a busy machine, so the answer now is the
            // lockout while the recorded revive is inside that window and none once it has lapsed; the recorded time decides either way.
            var recorded = revives[id];
            ctx.Assert(ReviveRulesService.IsWithinMidFightLockout(history.GetLastMidFightRevive(id), recorded.AddSeconds(30)),
                "the revive recorded before the reload is inside the lockout half a minute after it was recorded");
            // The clock is read on both sides of the validation: when both readings are on the same side of expiry the answer is exact,
            // and when the lockout lapsed between them either answer is right (the validation read the clock somewhere inside).
            var lockedBefore = ReviveRulesService.IsWithinMidFightLockout(recorded, DateTime.UtcNow);
            var actual = ReviveRules.ValidateResuscitation(caster, body);
            var lockedAfter = ReviveRulesService.IsWithinMidFightLockout(recorded, DateTime.UtcNow);
            var expected = lockedBefore ? ReviveRulesService.MidFightLockoutMessage : string.Empty;
            if (lockedBefore == lockedAfter)
                ctx.AssertEqual(expected, actual, "the lockout recorded before the reload still decides a mid-fight revive after it");
            else
                ctx.Assert(actual == ReviveRulesService.MidFightLockoutMessage || actual.Length == 0,
                    "the lockout lapsed during the check, so either answer is the recorded lockout deciding");
            // Each generation records the next revive itself, so the build after it adopts a revive this build wrote.
            ReviveRules.RecordResuscitation(caster, body);
            SetLocalString(module, Prefix + "REVIVE", history.GetLastMidFightRevive(id)!.Value.Ticks.ToString(CultureInfo.InvariantCulture));
            return lockedBefore;
        }

        /// <summary>The last phase: takes the player offline and lets the runner destroy the arena again.</summary>
        private static void Release(EngineTestContext ctx)
        {
            var module = GetModule();
            var body = GetLocalObject(module, Prefix + "BODY");
            var caster = GetLocalObject(module, Prefix + "CASTER");
            var enemy = GetLocalObject(module, Prefix + "ENEMY");
            using (PlayerAbilityFixture.Reattach(body, (uint)GetLocalInt(module, Prefix + "CLIENT"), GetLocalInt(module, Prefix + "WAS_PLAYER")))
            {
            }

            ctx.Track(body);
            ctx.Track(caster);
            ctx.Track(enemy);
            foreach (var name in new[] { "BODY", "CASTER", "ENEMY" })
                DeleteLocalObject(module, Prefix + name);
            foreach (var name in new[] { "CLIENT", "WAS_PLAYER", "VERIFIED", "PREPARED" })
                DeleteLocalInt(module, Prefix + name);
            foreach (var name in new[] { "ID", "DEATH", "REVIVE", "TOKEN" })
                DeleteLocalString(module, Prefix + name);
            DeleteLocalInt(module, EngineTest.KeepArenaVariable);
        }
    }
}
