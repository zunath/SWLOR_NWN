using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// The droid instruction rules and the AI target and score services across hot reloads. The scenario runs in every generation of the
    /// build like <see cref="HotReloadPlayersEngineTests"/> (a run whose token matches the module's is skipped), and in the build it runs in
    /// checks that
    /// <list type="bullet">
    /// <item>exactly one <see cref="DroidInstructionsService"/> handler is registered for module cache loading, and it is this build's class;</item>
    /// <item>the companion lookup of this build holds a droid controller reader that was built with this build's instruction rules, so the
    /// registration the rules make at boot reached the new instances;</item>
    /// <item>an NPC with enmity toward a player picks that player through an <see cref="AIContext"/> built from this build's services, and the
    /// AI target and score services of this build agree: the ally attacker falls back to the enmity target and a taunt scores while the threat
    /// has not been secured.</item>
    /// </list>
    /// Reload is off in the normal engine sweep, so there the scenario skips; it runs with <c>scripts/run-hot-reload-check.sh
    /// --engine-filter HotReloadPlayers --reloads 2</c>.
    /// </summary>
    public static class HotReloadAIInstructionsEngineTests
    {
        private const string Prefix = "SWLOR_HRAI_";
        private const string MynockResref = "mynock";

        // One per loaded build: a run whose token differs from the module's is the first run of a new generation.
        private static readonly string GenerationToken = Guid.NewGuid().ToString("N");

        [EngineTest("The droid instruction rules register with this build's companion lookup and an NPC picks its target through this build's AI services after a hot reload",
            Category = "HotReloadPlayers", TimeoutSeconds = 120f)]
        public static async Task InstructionRulesAndAITargetsBindToEachBuild(EngineTestContext ctx)
        {
            if (Environment.GetEnvironmentVariable("SWLOR_HOT_RELOAD")?.Trim().ToLowerInvariant() is not ("true" or "1" or "yes"))
                ctx.Skip("Hot reload is off; run scripts/run-hot-reload-check.sh --engine-filter HotReloadPlayers --reloads 2.");

            var module = GetModule();
            if (GetLocalString(module, Prefix + "TOKEN") == GenerationToken)
                ctx.Skip("No reload since the last phase of this scenario ran.");

            VerifyHandler(ctx);
            VerifyRegistration(ctx);
            var picked = await VerifyTargetAsync(ctx);

            var verified = GetLocalInt(module, Prefix + "VERIFIED") + 1;
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", verified);
            ctx.SetResultDetail($"phase {verified}: the registration handler is this build's, the lookup's reader holds this build's rules, {picked}");
        }

        private static void VerifyHandler(EngineTestContext ctx)
        {
            // Matched by name, not by type, so a registration left by the build before (a type of the same name in the old assembly) is
            // counted too and fails the single-registration check.
            var matching = ServerManager.Scripts.GetActionScripts(ScriptName.OnModuleCacheBefore)
                .Where(handler => handler.Action.Method.DeclaringType?.FullName == typeof(DroidInstructionsService).FullName
                                  && handler.Action.Method.Name == nameof(DroidInstructionsService.RegisterInstructions))
                .ToList();
            ctx.AssertEqual(1, matching.Count, "DroidInstructionsService.RegisterInstructions has exactly one registration for the module cache");
            ctx.AssertEqual(typeof(DroidInstructionsService), matching[0].Action.Method.DeclaringType,
                "the registration handler is this build's class, not the build before's");
            ctx.Assert(ReferenceEquals(matching[0].Action.Target, DroidInstructions),
                "the registration handler is bound to this build's instruction rules");
        }

        private static void VerifyRegistration(EngineTestContext ctx)
        {
            var reader = typeof(CompanionLookup).GetField("_reader", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(CompanionQuery);
            ctx.Assert(reader != null, "the registration at boot gave this build's companion lookup a droid controller reader");
            var instructions = typeof(DroidControllerReader).GetField("_instructions", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(reader);
            ctx.Assert(ReferenceEquals(instructions, DroidInstructions),
                "the reader of the lookup applies this build's instruction rules");
        }

        private static async Task<string> VerifyTargetAsync(EngineTestContext ctx)
        {
            using var player = await PlayerAbilityFixture.CreateAsync(ctx);
            var mynock = ctx.SpawnCreature(MynockResref, 2f);
            SetAILevel(mynock, AILevel.VeryLow);
            SetIsTemporaryEnemy(player.Creature, mynock);
            await ctx.WaitFrameAsync();
            EnmityChange.ModifyEnmity(player.Creature, mynock, 10);

            var context = new AIContext(CompanionTargetAuthority, Enmity, EnmityAttack, Stealth, mynock, AITriggerType.CombatRound,
                player.Creature, new AIProfile { Type = AIProfileType.Generic }, new AIState(), Array.Empty<uint>());
            ctx.AssertEqual(player.Creature, context.CurrentEnmityTarget, "the NPC aims at the player it holds enmity toward");
            ctx.AssertEqual(player.Creature, AITarget.AllyAttacker()(context),
                "with no ally holding enmity the ally attacker keeps the NPC's own target");
            ctx.AssertEqual(player.Creature, AITargetService.HighestEnmity()(context), "the highest enmity selector picks the same target");

            context.SetEvaluatedTarget(player.Creature);
            var threatened = Enmity.IsThreatSecured(player.Creature, mynock);
            var score = AIScore.ThreatControl(1)(context);
            ctx.AssertEqual(threatened ? 0 : AIScoreBand.ThreatControl + 1, score, "a taunt scores by what this build's enmity says about the threat");
            return $"the NPC picked the player and the taunt scored {score}";
        }
    }
}
