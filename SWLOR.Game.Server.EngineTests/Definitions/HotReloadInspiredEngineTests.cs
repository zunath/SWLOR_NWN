using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Threading.Tasks;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// What an Inspired effect keeps across hot reloads. The scenario spans generations of the build, so it keeps its state on the module and
    /// runs in phases, one per generation like <see cref="HotReloadPlayersEngineTests"/>: the first run applies Inspired, through
    /// <see cref="IPerformanceInspiredService"/>, to a headless player it leaves online; every later run, in the build it ran in, checks that
    /// <list type="bullet">
    /// <item>the effect is still on the player and is found by its key and by its type, the type being this build's
    /// <see cref="InspiredStatusEffect"/>, and reads as an <see cref="IInspiredStatusEffect"/> that holds the data it was applied with;</item>
    /// <item>its remaining duration reads the same through the interface and through the service, and is the time recorded before the reload
    /// less the time that passed;</item>
    /// <item>the Standing Ovation cooldown by player (<see cref="StandingOvationService"/>, carried across builds) still holds the entry
    /// written before the first reload.</item>
    /// </list>
    /// Reload is off in the normal engine sweep, so there the scenario skips; it runs with <c>scripts/run-hot-reload-check.sh
    /// --engine-filter HotReloadPlayers --reloads 2</c>.
    /// </summary>
    public sealed class HotReloadInspiredEngineTests
    {
        private const string Prefix = "SWLOR_HRQ_";
        private const int ReloadsToVerify = 2;
        private const double DurationSeconds = 3600.0;
        private const double ToleranceSeconds = 20.0;
        private const string OvationKey = "SWLOR_HRQ_OVATION_PROBE";

        // One per loaded build: a run whose token differs from the module's is the first run of a new generation.
        private static readonly string GenerationToken = Guid.NewGuid().ToString("N");

        public HotReloadInspiredEngineTests(IStatusEffectService statusEffect, IPerformanceInspiredService inspired,
            IStandingOvationService standingOvation)
        {
            StatusEffects = statusEffect;
            Inspired = inspired;
            StandingOvation = standingOvation;
        }

        private IStatusEffectService StatusEffects { get; }
        private IPerformanceInspiredService Inspired { get; }
        private IStandingOvationService StandingOvation { get; }

        [EngineTest("An Inspired effect is found by key and by type with the same remaining time and static state across hot reloads", Category = "HotReloadPlayers", TimeoutSeconds = 180f)]
        public async Task InspiredSurvivesReloads(EngineTestContext ctx)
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

            var remaining = Verify(ctx, creature);
            var verified = GetLocalInt(module, Prefix + "VERIFIED") + 1;
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", verified);
            ctx.SetResultDetail($"verified after reload {verified} of {ReloadsToVerify}: Inspired found by key and by type, {remaining:F1} seconds remain");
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
                var data = new InspiredEffectData { XPBonusPercent = 7, Might = 2, Requiem = true };
                ctx.Assert(Inspired.Apply(creature, data, DurationSeconds, false), "Inspired applies");
                ctx.Assert(Inspired.IsInspired(creature), "the player is Inspired");

                var now = DateTime.UtcNow;
                var expiresAt = now.AddSeconds(Inspired.GetRemainingSeconds(creature, now));
                SetLocalString(module, Prefix + "EXPIRES", expiresAt.Ticks.ToString(CultureInfo.InvariantCulture));
                SetLocalString(module, Prefix + "DATA", Describe(data));
                Ovations()[OvationKey] = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
                Verify(ctx, creature);
            }
            catch
            {
                // A failed prepare keeps nothing across reloads: the player goes offline here and the arena is not retained.
                Ovations().Remove(OvationKey);
                fixture.Dispose();
                throw;
            }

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

        /// <summary>The effect is on the player, found by key and by type, reads the same through the interface, and the carried cooldown is kept.</summary>
        private double Verify(EngineTestContext ctx, uint creature)
        {
            var module = GetModule();
            var type = StatusEffects.GetStatusEffectType(StatusEffectKey.Inspired);
            ctx.Assert(type == typeof(InspiredStatusEffect), "the Inspired key names this build's class");
            ctx.AssertEqual(typeof(InspiredStatusEffect).Assembly, type.Assembly, "the class comes from this build's assembly");

            ctx.Assert(StatusEffects.HasStatusEffect(creature, type), "Inspired is still on the player (by type)");
            var byKey = StatusEffects.FindStatusEffect(creature, type);
            ctx.Assert(byKey != null, "Inspired is found by its key");
            ctx.Assert(byKey!.GetType() == type, "the Inspired on the player is an instance of this build's class");
            ctx.Assert(ReferenceEquals(StatusEffects.GetStatusEffect(creature, type), byKey), "the exact-type read finds the same effect");
            ctx.Assert(Inspired.IsInspired(creature), "the service reads the player as Inspired");

            var effect = byKey as IInspiredStatusEffect;
            ctx.Assert(effect != null, "the effect reads as an IInspiredStatusEffect");
            var stored = GetLocalString(module, Prefix + "DATA");
            if (stored.Length > 0)
                ctx.AssertEqual(stored, Describe(effect!.Data), "the effect holds the data it was applied with");

            var now = DateTime.UtcNow;
            var throughInterface = effect!.GetRemainingDurationSeconds(now);
            var throughService = Inspired.GetRemainingSeconds(creature, now);
            ctx.AssertEqual((double)throughInterface, throughService, "the remaining time reads the same through the interface and the service");

            var expires = GetLocalString(module, Prefix + "EXPIRES");
            if (expires.Length > 0)
            {
                var expected = (new DateTime(long.Parse(expires, CultureInfo.InvariantCulture), DateTimeKind.Utc) - now).TotalSeconds;
                ctx.Assert(Math.Abs(expected - throughInterface) <= ToleranceSeconds,
                    $"the remaining time ({throughInterface:F1}) is the time recorded before the reload less what passed ({expected:F1})");
            }

            var ovations = Ovations();
            ctx.Assert(ovations.Contains(OvationKey), "the carried Standing Ovation table still holds the entry written before the reload");
            ctx.AssertEqual(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), (DateTime)ovations[OvationKey]!, "the carried entry is unchanged");
            ctx.AssertEqual(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), StandingOvation.GetLastOvation(OvationKey),
                "the service reads the carried entry");
            return throughInterface;
        }

        private static string Describe(InspiredEffectData data) =>
            $"xp={data.XPBonusPercent};might={data.Might};requiem={data.Requiem}";

        private IDictionary Ovations()
        {
            var field = typeof(StandingOvationService).GetField("_lastOvationByPlayer", BindingFlags.NonPublic | BindingFlags.Instance);
            return (IDictionary)field!.GetValue(StandingOvation)!;
        }

        /// <summary>The last phase: removes the effect and the probe entry, takes the player offline and lets the runner destroy the arena again.</summary>
        private void Release(EngineTestContext ctx)
        {
            var module = GetModule();
            var creature = GetLocalObject(module, Prefix + "CREATURE");
            StatusEffects.RemoveStatusEffect(StatusEffects.GetStatusEffectType(StatusEffectKey.Inspired), creature);
            Ovations().Remove(OvationKey);

            using (PlayerAbilityFixture.Reattach(creature, (uint)GetLocalInt(module, Prefix + "CLIENT"), GetLocalInt(module, Prefix + "WAS_PLAYER")))
            {
            }

            ctx.Track(creature);
            DeleteLocalObject(module, Prefix + "CREATURE");
            foreach (var name in new[] { "TOKEN", "EXPIRES", "DATA" })
                DeleteLocalString(module, Prefix + name);
            foreach (var name in new[] { "CLIENT", "WAS_PLAYER", "VERIFIED", "PREPARED" })
                DeleteLocalInt(module, Prefix + name);
            DeleteLocalInt(module, EngineTest.KeepArenaVariable);
        }
    }
}
