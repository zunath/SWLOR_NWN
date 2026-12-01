using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// What the droid event and despawn parts keep and rebuild across hot reloads (MaintainabilityRefactorCharacterCompanionsSplit.md, "What a hot
    /// reload must recheck"). The scenario spans generations of the build, so it keeps its state on the module and runs in phases, one per
    /// generation like <see cref="HotReloadPlayersEngineTests"/>: the first run summons a droid for a kept owner; every run, in the build it ran in,
    /// checks that
    /// <list type="bullet">
    /// <item>exactly one <see cref="DroidEventService"/> handler is registered for each of the thirteen events it listens to, and exactly one
    /// <see cref="DroidDespawnService"/> handler for each of the four it listens to, each bound to this build's instance;</item>
    /// <item>the droid summoned before the reload is still the owner's droid, and the code of this build acts on it: after the first reload the
    /// droid is killed and the death handler of this build clears the summon, then a new droid is summoned; after the second reload that droid is
    /// dismissed and the despawn code of this build removes it and keeps the saved record.</item>
    /// </list>
    /// Reload is off in the normal engine sweep, so there the scenario skips; it runs with <c>scripts/run-hot-reload-check.sh
    /// --engine-filter HotReloadPlayers --reloads 2</c>.
    /// </summary>
    public sealed class HotReloadDroidEngineTests
    {
        private const string Prefix = "SWLOR_HRD_";
        private const int ReloadsToVerify = 2;
        private const string SavedName = "HotReloadDroidRecord";
        private const string DroidObjectVariable = "ACTIVE_DROID";

        // One per loaded build: a run whose token differs from the module's is the first run of a new generation.
        private static readonly string GenerationToken = Guid.NewGuid().ToString("N");

        private static readonly string[] EventScripts =
        {
            ScriptName.OnDroidAssociateUsed, ScriptName.OnAppearanceEdit, ScriptName.OnDroidAttacked, ScriptName.OnDroidBlocked,
            ScriptName.OnDroidConversation, ScriptName.OnDroidDamaged, ScriptName.OnDroidDisturbed, ScriptName.OnDroidHeartbeat,
            ScriptName.OnDroidRest, ScriptName.OnDroidRoundEnd, ScriptName.OnDroidSpawn, ScriptName.OnDroidSpellCast,
            ScriptName.OnDroidUserDefined
        };

        private static readonly string[] DespawnScripts =
        {
            ScriptName.OnModuleExit, ScriptName.OnSpaceEnter, ScriptName.OnAssociateRemoveBefore, ScriptName.OnDroidDeath
        };

        public HotReloadDroidEngineTests(IDroidService droids, IDroidEventService droidEvents, IDroidDespawnService droidDespawns)
        {
            Droids = droids;
            DroidEvents = droidEvents;
            DroidDespawns = droidDespawns;
        }

        private IDroidService Droids { get; }
        private IDroidEventService DroidEvents { get; }
        private IDroidDespawnService DroidDespawns { get; }

        [EngineTest("A droid summoned before a hot reload still dies and despawns through the parts of the new build", Category = "HotReloadPlayers", TimeoutSeconds = 240f)]
        public async Task DroidSurvivesReloads(EngineTestContext ctx)
        {
            if (Environment.GetEnvironmentVariable("SWLOR_HOT_RELOAD")?.Trim().ToLowerInvariant() is not ("true" or "1" or "yes"))
                ctx.Skip("Hot reload is off; run scripts/run-hot-reload-check.sh --engine-filter HotReloadPlayers --reloads 2.");

            var module = GetModule();
            if (GetLocalInt(module, Prefix + "PREPARED") == 0)
            {
                await PrepareAsync(ctx);
                ctx.SetResultDetail($"prepared owner {GetLocalObject(module, Prefix + "OWNER")} with droid {GetLocalObject(module, Prefix + "DROID")}: reload the server {ReloadsToVerify} times to verify");
                return;
            }

            if (GetLocalString(module, Prefix + "TOKEN") == GenerationToken)
                ctx.Skip("No reload since the last phase of this scenario ran.");

            // Any failure past this point must not leave the kept player, arena and module state behind for later runs; a skip above keeps them.
            try
            {
                var owner = GetLocalObject(module, Prefix + "OWNER");
                var controller = GetLocalObject(module, Prefix + "CONTROLLER");
                var droid = GetLocalObject(module, Prefix + "DROID");
                ctx.Assert(GetIsObjectValid(owner), "the kept owner still exists");
                ctx.Assert(GetIsObjectValid(controller), "the kept controller still exists");
                AssertHandlers(ctx);
                ctx.Assert(GetIsObjectValid(droid) && Droids.IsDroid(droid), "the droid summoned before the reload still exists");
                ctx.AssertEqual(droid, Droids.GetDroid(owner), "the droid summoned before the reload is still the owner's droid");
                ctx.AssertEqual(controller, Droids.GetControllerItem(droid), "the droid still reads its controller");

                var verified = GetLocalInt(module, Prefix + "VERIFIED") + 1;
                if (verified < ReloadsToVerify)
                {
                    await VerifyDeath(ctx, owner, controller, droid);
                    droid = await SpawnAsync(ctx, owner, controller);
                    ctx.Untrack(droid);
                    SetLocalObject(module, Prefix + "DROID", droid);
                }
                else
                {
                    await VerifyDismissal(ctx, owner, controller, droid);
                }

                SetLocalString(module, Prefix + "TOKEN", GenerationToken);
                SetLocalInt(module, Prefix + "VERIFIED", verified);
                ctx.SetResultDetail($"verified after reload {verified} of {ReloadsToVerify}");
                if (verified >= ReloadsToVerify)
                    Release(ctx);
            }
            catch
            {
                Release(ctx);
                throw;
            }

            await ctx.WaitFrameAsync();
        }

        private async Task PrepareAsync(EngineTestContext ctx)
        {
            var module = GetModule();
            var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var owner = fixture.Creature;
            var controller = OBJECT_INVALID;
            var droid = OBJECT_INVALID;
            try
            {
                controller = await CreateController(ctx, owner);
                var record = Droids.LoadConstructedDroid(controller);
                record.Name = SavedName;
                Droids.SaveConstructedDroid(controller, record);
                droid = await SpawnAsync(ctx, owner, controller);
                AssertHandlers(ctx);
            }
            catch
            {
                // A failed prepare keeps nothing across reloads: the player goes offline here, the context still tracks the player and
                // the droid and cleans them up, and the arena is not retained.
                fixture.Dispose();
                throw;
            }

            // Only a prepare that succeeded keeps the player, the droid and the arena for the next generation.
            ctx.Untrack(owner);
            ctx.Untrack(droid);
            fixture.KeepAcrossReloads();
            SetLocalInt(module, EngineTest.KeepArenaVariable, 1);

            SetLocalObject(module, Prefix + "OWNER", owner);
            SetLocalObject(module, Prefix + "CONTROLLER", controller);
            SetLocalObject(module, Prefix + "DROID", droid);
            SetLocalInt(module, Prefix + "CLIENT", (int)fixture.ClientId);
            SetLocalInt(module, Prefix + "WAS_PLAYER", fixture.WasPlayer);
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", 0);
            SetLocalInt(module, Prefix + "PREPARED", 1);
        }

        private void AssertHandlers(EngineTestContext ctx)
        {
            foreach (var script in EventScripts)
                AssertOneHandler(ctx, script, nameof(DroidEventService), DroidEvents);
            foreach (var script in DespawnScripts)
                AssertOneHandler(ctx, script, nameof(DroidDespawnService), DroidDespawns);
        }

        private static void AssertOneHandler(EngineTestContext ctx, string script, string service, object instance)
        {
            var own = ServerManager.Scripts.GetActionScripts(script)
                .Where(entry => entry.Name.Contains(service))
                .ToList();
            ctx.AssertEqual(1, own.Count, $"exactly one {service} handler is registered for {script}");
            ctx.Assert(ReferenceEquals(own[0].Action.Target, instance), $"the {script} handler of {service} is bound to this build's instance");
        }

        /// <summary>The death handler of this build clears the summon of a droid summoned before the reload, and the saved record stays.</summary>
        private async Task VerifyDeath(EngineTestContext ctx, uint owner, uint controller, uint droid)
        {
            await ctx.ExecuteInCreatureContextAsync(droid, () => ApplyEffectToObject(DurationType.Instant, EffectDeath(), droid));
            await ctx.WaitUntilAsync(() => !GetIsObjectValid(Droids.GetDroid(owner)), 5f, "the death handler of this build to clear the droid's summon");
            ctx.Assert(!GetIsObjectValid(GetLocalObject(owner, DroidObjectVariable)), "the owner no longer holds the dead droid");
            ctx.Assert(!GetIsObjectValid(GetLocalObject(droid, "ACTIVE_DROID_ITEM")), "the dead droid no longer links to its controller");
            ctx.AssertEqual(SavedName, Droids.LoadConstructedDroid(controller).Name, "the controller keeps the droid's saved record");
            if (GetIsObjectValid(droid))
                DestroyObject(droid);
            await ctx.WaitFrameAsync();
        }

        /// <summary>The despawn code of this build removes a droid summoned before the reload and keeps the saved record.</summary>
        private async Task VerifyDismissal(EngineTestContext ctx, uint owner, uint controller, uint droid)
        {
            await ctx.ExecuteInCreatureContextAsync(owner, DroidDespawns.RemoveAssociate);
            await ctx.WaitUntilAsync(() => !GetIsObjectValid(droid), 5f, "the despawn code of this build to dismiss the droid");
            ctx.Assert(!GetIsObjectValid(Droids.GetDroid(owner)), "the owner no longer has a droid");
            ctx.Assert(!GetIsObjectValid(Droids.GetControllerItem(droid)), "the dismissed droid no longer links to its controller");
            ctx.AssertEqual(SavedName, Droids.LoadConstructedDroid(controller).Name, "the controller keeps the droid's saved record");
        }

        private async Task<uint> SpawnAsync(EngineTestContext ctx, uint owner, uint controller)
        {
            var droid = OBJECT_INVALID;
            await ctx.ExecuteInCreatureContextAsync(owner, () =>
            {
                Droids.SpawnDroid(owner, controller);
                droid = Droids.GetDroid(owner);
                ctx.Assert(GetIsObjectValid(droid), "the droid spawned");
                ctx.Track(droid);
            });
            await ctx.DelaySecondsAsync(0.5f);
            return droid;
        }

        private static async Task<uint> CreateController(EngineTestContext ctx, uint owner)
        {
            var controller = OBJECT_INVALID;
            await ctx.ExecuteInCreatureContextAsync(owner, () =>
            {
                controller = CreateItemOnObject(DroidService.DroidControlItemResref, owner);
                ctx.Assert(GetIsObjectValid(controller), "the controller exists");
                foreach (var stat in new[] { DroidStatSubType.MGT, DroidStatSubType.PER, DroidStatSubType.VIT,
                             DroidStatSubType.WIL, DroidStatSubType.AGI, DroidStatSubType.SOC })
                    AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.DroidStat, (int)stat, 20), controller);
                AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.HP, 200), controller);
            });
            await ctx.WaitFrameAsync();
            return controller;
        }

        /// <summary>The last phase, or a failed one: takes the kept owner offline and lets the runner destroy the arena and what the context tracks.</summary>
        private void Release(EngineTestContext ctx)
        {
            var module = GetModule();
            var owner = GetLocalObject(module, Prefix + "OWNER");
            using (PlayerAbilityFixture.Reattach(owner, (uint)GetLocalInt(module, Prefix + "CLIENT"), GetLocalInt(module, Prefix + "WAS_PLAYER")))
            {
            }

            ctx.Track(owner);
            var droid = GetLocalObject(module, Prefix + "DROID");
            if (GetIsObjectValid(droid))
            {
                ctx.Untrack(droid);
                ctx.Track(droid);
            }

            foreach (var name in new[] { "OWNER", "CONTROLLER", "DROID" })
                DeleteLocalObject(module, Prefix + name);
            DeleteLocalString(module, Prefix + "TOKEN");
            foreach (var name in new[] { "CLIENT", "WAS_PLAYER", "VERIFIED", "PREPARED" })
                DeleteLocalInt(module, Prefix + name);
            DeleteLocalInt(module, EngineTest.KeepArenaVariable);
        }
    }
}
