using System.Linq;
using System.Threading.Tasks;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Administration;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// The handlers of <see cref="DMActions"/>, <see cref="LightsaberAudio"/> and <see cref="PlayerTemporaryEffects"/> across hot reloads
    /// (MaintainabilityRefactorHotReload.md). The scenario spans generations of the build, so it keeps its state on the module and runs
    /// in phases, one per generation like <see cref="HotReloadPlayersEngineTests"/>: the first run leaves a headless player online with
    /// a lightsaber in hand and its hum silenced, as stealth leaves it; every later run, in the build it ran in, checks that
    /// <list type="bullet">
    /// <item>each of the eight handlers has exactly one registration for its event, and that one is this build's moved class (the type of
    /// this build's assembly, not the build before's), so a reload neither drops nor doubles a handler;</item>
    /// <item>the hum silenced before the reload is still silenced, and this build's <see cref="LightsaberAudio.RestoreAfterHidden"/> gives
    /// it back (the call stealth makes on leaving stealth), after which the build silences it again for the build after it.</item>
    /// </list>
    /// Reload is off in the normal engine sweep, so there the scenario skips; it runs with <c>scripts/run-hot-reload-check.sh
    /// --engine-filter HotReloadPlayers --reloads 2</c>.
    /// </summary>
    public sealed class HotReloadPlayerEffectsEngineTests
    {
        private const string Prefix = "SWLOR_HRE_";
        private const string HumTag = "LIGHTSABER_HUM";
        private const int ReloadsToVerify = 2;

        // One per loaded build: a run whose token differs from the module's is the first run of a new generation.
        private static readonly string GenerationToken = Guid.NewGuid().ToString("N");

        private static readonly (string Event, Type Owner, string Method)[] MovedHandlers =
        {
            (ScriptName.OnDMSpawnObjectAfter, typeof(DMActions), nameof(DMActions.OnDMSpawnObject)),
            (ScriptName.OnDMGiveXPBefore, typeof(DMActions), nameof(DMActions.GrantRPXPViaDMCommand)),
            (ScriptName.OnDMGiveLevelBefore, typeof(DMActions), nameof(DMActions.DisableGiveLevel)),
            (ScriptName.OnDMJumpAllPlayersToPointBefore, typeof(DMActions), nameof(DMActions.DisableTeleportAll)),
            (ScriptName.OnModuleEquip, typeof(LightsaberAudio), nameof(LightsaberAudio.EquipLightsaber)),
            (ScriptName.OnModuleUnequip, typeof(LightsaberAudio), nameof(LightsaberAudio.UnequipLightsaber)),
            (ScriptName.OnModuleEnter, typeof(PlayerTemporaryEffects), nameof(PlayerTemporaryEffects.ApplyTemporaryEffects)),
            (ScriptName.OnSpaceExit, typeof(PlayerTemporaryEffects), nameof(PlayerTemporaryEffects.RestoreGhostOnSpaceExit))
        };

        [EngineTest("The DM, lightsaber and login effect handlers bind to each build's own classes and a silenced saber hum returns after a hot reload",
            Category = "HotReloadPlayers", TimeoutSeconds = 120f)]
        public async Task HandlersAndHumSurviveReloads(EngineTestContext ctx)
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

            VerifyHandlers(ctx);
            var restored = VerifyHum(ctx);
            var verified = GetLocalInt(module, Prefix + "VERIFIED") + 1;
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", verified);
            ctx.SetResultDetail($"verified after reload {verified} of {ReloadsToVerify}: 8 handlers bound once each to this build, the hum {restored}");
            if (verified >= ReloadsToVerify)
                Release(ctx);

            await ctx.WaitFrameAsync();
        }

        private static async Task PrepareAsync(EngineTestContext ctx)
        {
            var module = GetModule();
            var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var body = fixture.Creature;
            await ctx.WaitFrameAsync();
            // The headless player has no class or skills, so the item is put in hand the way the engine does for any equip.
            var saber = OBJECT_INVALID;
            await ctx.ExecuteInCreatureContextAsync(body, () => saber = CreateItemOnObject("valcl4", body));
            await ctx.WaitFrameAsync();
            ctx.Assert(GetIsObjectValid(saber), "the lightsaber is created");
            await ctx.ExecuteInCreatureContextAsync(body, () => CreaturePlugin.RunEquip(body, saber, InventorySlot.RightHand));
            await ctx.WaitFrameAsync();
            ctx.AssertEqual(saber, GetItemInSlot(InventorySlot.RightHand, body), "the lightsaber is in the right hand");
            ctx.AssertEqual(BaseItem.Lightsaber, GetBaseItemType(saber), "the player holds a lightsaber");

            // The equip handler gives a held saber its hum (the headless player may not raise the equip event), and the stealth
            // call silences every hum, so the hum is brought to one and then silenced as stealth does.
            LightsaberAudio.RestoreAfterHidden(body);
            ctx.AssertEqual(1, CountHum(body), "one saber has one hum");
            LightsaberAudio.SilenceWhileHidden(body);
            await ctx.WaitFrameAsync();
            ctx.AssertEqual(0, CountHum(body), "stealth silences the hum");

            ctx.Untrack(body);
            fixture.KeepAcrossReloads();
            SetLocalInt(module, EngineTest.KeepArenaVariable, 1);
            SetLocalObject(module, Prefix + "BODY", body);
            SetLocalInt(module, Prefix + "CLIENT", (int)fixture.ClientId);
            SetLocalInt(module, Prefix + "WAS_PLAYER", fixture.WasPlayer);
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", 0);
            SetLocalInt(module, Prefix + "PREPARED", 1);
        }

        private static void VerifyHandlers(EngineTestContext ctx)
        {
            foreach (var (script, owner, method) in MovedHandlers)
            {
                var matching = ServerManager.Scripts.GetActionScripts(script)
                    .Where(handler => handler.Action.Method.DeclaringType == owner && handler.Action.Method.Name == method)
                    .ToList();
                ctx.AssertEqual(1, matching.Count, $"{owner.Name}.{method} has exactly one registration for {script}");
                ctx.AssertEqual(owner.Assembly, matching[0].Action.Method.DeclaringType!.Assembly,
                    $"{owner.Name}.{method} is this build's class, not the build before's");
            }
        }

        /// <summary>The hum stays silenced across the reload, and this build's restore gives it back.</summary>
        private static string VerifyHum(EngineTestContext ctx)
        {
            var body = GetLocalObject(GetModule(), Prefix + "BODY");
            ctx.Assert(GetIsObjectValid(body) && GetIsPC(body), "the kept player is still online");
            ctx.AssertEqual(0, CountHum(body), "the hum silenced before the reload is still silenced after it");

            LightsaberAudio.RestoreAfterHidden(body);
            ctx.AssertEqual(1, CountHum(body), "this build's code gives the silenced hum back");

            // Silenced again, so the next build has the same job to do.
            LightsaberAudio.SilenceWhileHidden(body);
            ctx.AssertEqual(0, CountHum(body), "this build silences it again for the build after it");
            return "was restored by this build's code and silenced again";
        }

        private static int CountHum(uint creature)
        {
            var count = 0;
            for (var effect = GetFirstEffect(creature); GetIsEffectValid(effect); effect = GetNextEffect(creature))
            {
                if (GetEffectTag(effect) == HumTag)
                    count++;
            }

            return count;
        }

        /// <summary>The last phase: takes the player offline and lets the runner destroy the arena again.</summary>
        private static void Release(EngineTestContext ctx)
        {
            var module = GetModule();
            var body = GetLocalObject(module, Prefix + "BODY");
            using (PlayerAbilityFixture.Reattach(body, (uint)GetLocalInt(module, Prefix + "CLIENT"), GetLocalInt(module, Prefix + "WAS_PLAYER")))
            {
            }

            ctx.Track(body);
            DeleteLocalObject(module, Prefix + "BODY");
            foreach (var name in new[] { "CLIENT", "WAS_PLAYER", "VERIFIED", "PREPARED" })
                DeleteLocalInt(module, Prefix + name);
            DeleteLocalString(module, Prefix + "TOKEN");
            DeleteLocalInt(module, EngineTest.KeepArenaVariable);
        }
    }
}
