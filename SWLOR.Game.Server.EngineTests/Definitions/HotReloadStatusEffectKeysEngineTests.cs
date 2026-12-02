using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// What the status effect keys and the typed creators keep and rebuild across hot reloads. The scenario spans generations of the build, so it keeps its state on the module and runs in phases, one per generation
    /// like <see cref="HotReloadPlayersEngineTests"/>: the first run applies Weakened, built from its key, to a headless player it leaves
    /// online; every run, in the build it ran in, checks that
    /// <list type="bullet">
    /// <item>exactly one <see cref="StatusEffectCatalogService"/> handler is registered for the module cache event, bound to this build's
    /// instance, and that instance holds this build's key table (<see cref="IStatusEffectKeyTable"/>), as the application service holds this
    /// build's factory (<see cref="IStatusEffectFactory"/>);</item>
    /// <item>every key resolves, through the catalog, the status effect service and the application service, to the class of this build's
    /// assembly that the catalog registered when the module cached;</item>
    /// <item>every effect applied before the reload is still on the player and is found by its key and by its type, the type being this
    /// build's: the carried tracker holds an instance of the new build's class;</item>
    /// <item>the creators of this build build their classes (an effect from a typed creator is applied in each phase and found after the next reload).</item>
    /// </list>
    /// Reload is off in the normal engine sweep, so there the scenario skips; it runs with <c>scripts/run-hot-reload-check.sh
    /// --engine-filter HotReloadPlayers --reloads 2</c>.
    /// </summary>
    public sealed class HotReloadStatusEffectKeysEngineTests
    {
        private const string Prefix = "SWLOR_HRY_";
        private const int ReloadsToVerify = 2;
        private const float DurationSeconds = 3600f;

        // One per loaded build: a run whose token differs from the module's is the first run of a new generation.
        private static readonly string GenerationToken = Guid.NewGuid().ToString("N");

        // The effects applied in each phase: the first from its key, the second from a typed creator.
        private static readonly StatusEffectKey[] AppliedKeys = { StatusEffectKey.Weakened, StatusEffectKey.Sunder };

        public HotReloadStatusEffectKeysEngineTests(
            IStatusEffectService statusEffect,
            IStatusEffectApplicationService application,
            IStatusEffectCatalogService catalog,
            IStatusEffectKeyTable keyTable,
            IStatusEffectFactory factory)
        {
            StatusEffects = statusEffect;
            Application = application;
            Catalog = catalog;
            KeyTable = keyTable;
            Factory = factory;
        }

        private IStatusEffectService StatusEffects { get; }
        private IStatusEffectApplicationService Application { get; }
        private IStatusEffectCatalogService Catalog { get; }
        private IStatusEffectKeyTable KeyTable { get; }
        private IStatusEffectFactory Factory { get; }

        [EngineTest("An applied status effect is found by key and by type, and the catalog holds this build's key table and factory, across hot reloads", Category = "HotReloadPlayers", TimeoutSeconds = 180f)]
        public async Task StatusKeysSurviveReloads(EngineTestContext ctx)
        {
            if (Environment.GetEnvironmentVariable("SWLOR_HOT_RELOAD")?.Trim().ToLowerInvariant() is not ("true" or "1" or "yes"))
                ctx.Skip("Hot reload is off; run scripts/run-hot-reload-check.sh --engine-filter HotReloadPlayers --reloads 2.");

            var module = GetModule();
            if (GetLocalInt(module, Prefix + "PREPARED") == 0)
            {
                await PrepareAsync(ctx);
                ctx.SetResultDetail($"prepared {GetLocalObject(module, Prefix + "CREATURE")}: reload the server {ReloadsToVerify} times to verify");
                return;
            }

            if (GetLocalString(module, Prefix + "TOKEN") == GenerationToken)
                ctx.Skip("No reload since the last phase of this scenario ran.");

            var creature = GetLocalObject(module, Prefix + "CREATURE");
            ctx.Assert(GetIsObjectValid(creature) && GetIsPC(creature), "the kept player is still online");

            var verified = GetLocalInt(module, Prefix + "VERIFIED") + 1;
            VerifyWiring(ctx);
            VerifyAppliedEffects(ctx, creature, verified);
            if (verified < ReloadsToVerify)
                Apply(ctx, creature, AppliedKeys[verified]);

            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", verified);
            ctx.SetResultDetail($"verified after reload {verified} of {ReloadsToVerify}: {verified} applied effect(s) found by key and by type");
            if (verified >= ReloadsToVerify)
                Release(ctx);

            await ctx.WaitFrameAsync();
        }

        private async Task PrepareAsync(EngineTestContext ctx)
        {
            var module = GetModule();
            var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var creature = fixture.Creature;
            try
            {
                VerifyWiring(ctx);
                Apply(ctx, creature, AppliedKeys[0]);
                VerifyAppliedEffects(ctx, creature, 1);
            }
            catch
            {
                // A failed prepare keeps nothing across reloads: the player goes offline here, the context still tracks the
                // player and cleans it up, and the arena is not retained.
                fixture.Dispose();
                throw;
            }

            // Only a prepare that succeeded keeps the player and the arena for the next generation.
            ctx.Untrack(creature);
            fixture.KeepAcrossReloads();
            SetLocalInt(module, EngineTest.KeepArenaVariable, 1);

            SetLocalObject(module, Prefix + "CREATURE", creature);
            SetLocalInt(module, Prefix + "CLIENT", (int)fixture.ClientId);
            SetLocalInt(module, Prefix + "WAS_PLAYER", fixture.WasPlayer);
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", 0);
            SetLocalInt(module, Prefix + "PREPARED", 1);
        }

        /// <summary>The catalog and the application service of this build, the key table and the factory they hold, and every key.</summary>
        private void VerifyWiring(EngineTestContext ctx)
        {
            var handlers = ServerManager.Scripts.GetActionScripts(ScriptName.OnModuleCacheBefore)
                .Where(entry => entry.Name.Contains(nameof(StatusEffectCatalogService)))
                .ToList();
            ctx.AssertEqual(1, handlers.Count, "exactly one StatusEffectCatalogService handler is registered for the module cache event");
            ctx.Assert(ReferenceEquals(handlers[0].Action.Target, Catalog), "the catalog's cache handler is bound to this build's instance");

            ctx.Assert(ReferenceEquals(ServiceInternals.Field<IStatusEffectCatalogService, IStatusEffectKeyTable>("_keyTable"), KeyTable),
                "this build's catalog holds this build's key table");
            ctx.Assert(ReferenceEquals(ServiceInternals.Field<IStatusEffectApplicationService, IStatusEffectFactory>("_factory"), Factory),
                "this build's application service holds this build's factory");
            ctx.Assert(ReferenceEquals(ServiceInternals.Field<IStatusEffectService, IStatusEffectCatalogService>("_statusCatalog"), Catalog),
                "this build's status effect service reads this build's catalog");

            var buildAssembly = KeyTable.GetType().Assembly;
            var keys = Enum.GetValues<StatusEffectKey>().Where(key => key != StatusEffectKey.Invalid).ToList();
            ctx.AssertEqual(71, keys.Count, "the 71 keys");
            foreach (var key in keys)
            {
                var type = KeyTable.GetStatusEffectType(key);
                ctx.Assert(type != null && type.Name == $"{key}StatusEffect", $"{key} resolves to its class");
                ctx.Assert(ReferenceEquals(type!.Assembly, buildAssembly), $"{key} resolves to a class of this build's assembly");
                ctx.Assert(ReferenceEquals(Catalog.GetStatusEffectType(key), type), $"the catalog answers the key table's type for {key}");
                ctx.Assert(ReferenceEquals(StatusEffects.GetStatusEffectType(key), type), $"the status effect service answers the key table's type for {key}");
                ctx.Assert(ReferenceEquals(Application.GetStatusEffectType(key), type), $"the application service answers the key table's type for {key}");
                ctx.Assert(Catalog.HasStatusEffectDefinition(type), $"the catalog registered {key} when the module cached");
            }

            ctx.Assert(Catalog.GetStatusEffectType(StatusEffectKey.Invalid) == null, "Invalid names no class");
        }

        /// <summary>The effects applied in the earlier phases are on the player, and this build finds each by its key and by its type.</summary>
        private void VerifyAppliedEffects(EngineTestContext ctx, uint creature, int count)
        {
            foreach (var key in AppliedKeys.Take(count))
            {
                var type = StatusEffects.GetStatusEffectType(key);
                ctx.Assert(StatusEffects.HasStatusEffect(creature, type), $"{key} is still on the player (by type)");
                var byKey = StatusEffects.FindStatusEffect(creature, type);
                ctx.Assert(byKey != null, $"{key} is found by its key");
                ctx.Assert(byKey!.GetType() == type, $"the {key} on the player is an instance of this build's class");
                ctx.Assert(ReferenceEquals(StatusEffects.GetStatusEffect(creature, type), byKey), $"the exact-type read finds the same {key} effect");
            }

            ctx.Assert(StatusEffects.FindStatusEffect(creature, StatusEffects.GetStatusEffectType(StatusEffectKey.Hemorrhage)) == null,
                "an effect the player does not have is not found");
        }

        private void Apply(EngineTestContext ctx, uint creature, StatusEffectKey key)
        {
            // The first key is built from the key; the later ones from a typed creator.
            var effect = key == StatusEffectKey.Sunder ? Factory.CreateSunder(15) : Application.CreateStatusEffect(key);
            ctx.Assert(effect.GetType() == StatusEffects.GetStatusEffectType(key), $"the effect built for {key} is its class");
            ctx.Assert(Application.ApplyStatusEffect(creature, creature, effect, DurationSeconds), $"{key} applies");
        }

        /// <summary>The last phase: removes the effects, takes the player offline and lets the runner destroy the arena again.</summary>
        private void Release(EngineTestContext ctx)
        {
            var module = GetModule();
            var creature = GetLocalObject(module, Prefix + "CREATURE");
            foreach (var key in AppliedKeys)
                StatusEffects.RemoveStatusEffect(StatusEffects.GetStatusEffectType(key), creature);

            using (PlayerAbilityFixture.Reattach(creature, (uint)GetLocalInt(module, Prefix + "CLIENT"), GetLocalInt(module, Prefix + "WAS_PLAYER")))
            {
            }

            ctx.Track(creature);
            DeleteLocalObject(module, Prefix + "CREATURE");
            DeleteLocalString(module, Prefix + "TOKEN");
            foreach (var name in new[] { "CLIENT", "WAS_PLAYER", "VERIFIED", "PREPARED" })
                DeleteLocalInt(module, Prefix + name);
            DeleteLocalInt(module, EngineTest.KeepArenaVariable);
        }
    }
}
