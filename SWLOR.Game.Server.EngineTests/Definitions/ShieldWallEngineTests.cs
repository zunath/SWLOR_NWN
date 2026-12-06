using System.Linq;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class ShieldWallEngineTests
    {
        private const string CreatureResref = "nw_bandit001";
        private const float InsideOffsetMeters = 2f;
        private const float OutsideOffsetMeters = 8f;
        private const float CoverageWaitSeconds = 4f;

        /// <summary>
        /// Shield Wall covers party members only while they stand inside its radius: leaving drops the
        /// reduction, returning restores it, a creature outside the party never gets it, and the
        /// channel's interruption releases everyone.
        /// </summary>
        [EngineTest("Shield Wall covers party members only inside its radius", Category = "ShieldWall", TimeoutSeconds = 60f)]
        public static async Task ShieldWallCoversOnlyInsideItsRadius(EngineTestContext ctx)
        {
            var channeler = await SpawnHeldCreatureAsync(ctx, 0f, 0f);
            var ally = await SpawnHeldCreatureAsync(ctx, InsideOffsetMeters, 0f);
            var outsider = await SpawnHeldCreatureAsync(ctx, 0f, InsideOffsetMeters);
            await JoinPartyAsync(ctx, channeler, ally);

            await StartChannelAsync(ctx, channeler, 35);
            AssertCoveredBy(ctx, channeler, channeler, 35, "the channeler");
            AssertCoveredBy(ctx, ally, channeler, 35, "the ally inside the radius");
            ctx.Assert(!HasShieldWall(outsider), "a creature outside the party never receives Shield Wall");

            MoveTo(ctx, ally, OutsideOffsetMeters, 0f);
            await ctx.WaitUntilAsync(() => !HasShieldWall(ally), CoverageWaitSeconds,
                "the ally to lose Shield Wall after leaving the radius");
            AssertCoveredBy(ctx, channeler, channeler, 35, "the channeler after the ally leaves");

            MoveTo(ctx, ally, InsideOffsetMeters, 0f);
            await ctx.WaitUntilAsync(() => HasShieldWall(ally), CoverageWaitSeconds,
                "the ally to regain Shield Wall after returning to the radius");
            AssertCoveredBy(ctx, ally, channeler, 35, "the ally back inside the radius");
            ctx.Assert(!HasShieldWall(outsider), "the outsider still has no Shield Wall");

            var interrupt = AbilityCatalog.GetAbilityDetail(FeatType.ShieldWall2).ChannelInterruptAction;
            await ctx.ExecuteInCreatureContextAsync(channeler, () => interrupt(channeler));
            ctx.Assert(!StatusEffect.HasStatusEffect<ShieldWallChannelStatusEffect>(channeler), "interrupting ends the channel");
            ctx.Assert(!HasShieldWall(channeler), "interrupting removes the channeler's Shield Wall");
            ctx.Assert(!HasShieldWall(ally), "interrupting removes the ally's Shield Wall");
        }

        /// <summary>
        /// A creature inside two walls takes only the stronger, and falls back to the weaker one when
        /// the stronger channel ends instead of losing its cover.
        /// </summary>
        [EngineTest("Overlapping Shield Walls cover with the strongest and never stack", Category = "ShieldWall", TimeoutSeconds = 60f)]
        public static async Task OverlappingShieldWallsUseTheStrongest(EngineTestContext ctx)
        {
            var weakChanneler = await SpawnHeldCreatureAsync(ctx, 0f, 0f);
            var strongChanneler = await SpawnHeldCreatureAsync(ctx, InsideOffsetMeters, 0f);
            var ally = await SpawnHeldCreatureAsync(ctx, 1f, 1f);
            await JoinPartyAsync(ctx, weakChanneler, strongChanneler);
            await JoinPartyAsync(ctx, weakChanneler, ally);
            ctx.Assert(Party.IsInParty(strongChanneler, ally), "both henchmen share the party");

            await StartChannelAsync(ctx, weakChanneler, 20);
            AssertCoveredBy(ctx, ally, weakChanneler, 20, "the ally inside the weaker wall");

            await StartChannelAsync(ctx, strongChanneler, 35);
            AssertCoveredBy(ctx, ally, strongChanneler, 35, "the ally inside both walls");
            AssertCoveredBy(ctx, weakChanneler, strongChanneler, 35, "the weaker channeler inside the stronger wall");
            AssertCoveredBy(ctx, strongChanneler, strongChanneler, 35, "the stronger channeler");

            // Several pulses later the walls still have not traded the ally back and forth or stacked.
            await ctx.DelaySecondsAsync(3f);
            AssertCoveredBy(ctx, ally, strongChanneler, 35, "the ally after several pulses of both walls");
            ctx.AssertEqual(1, StatusEffect.GetCreatureStatusEffects(ally).GetAllEffects()
                .Count(effect => effect is ShieldWallStatusEffect), "Shield Wall instances on the ally");

            await ctx.ExecuteInCreatureContextAsync(strongChanneler, () =>
                StatusEffect.RemoveStatusEffect(strongChanneler, typeof(ShieldWallChannelStatusEffect), false));
            AssertCoveredBy(ctx, ally, weakChanneler, 20, "the ally once the stronger wall ends");
            AssertCoveredBy(ctx, weakChanneler, weakChanneler, 20, "the weaker channeler once the stronger wall ends");
            AssertCoveredBy(ctx, strongChanneler, weakChanneler, 20, "the former stronger channeler inside the weaker wall");

            await ctx.ExecuteInCreatureContextAsync(weakChanneler, () =>
                StatusEffect.RemoveStatusEffect(weakChanneler, typeof(ShieldWallChannelStatusEffect), false));
            ctx.Assert(!HasShieldWall(ally) && !HasShieldWall(weakChanneler) && !HasShieldWall(strongChanneler),
                "no Shield Wall remains once both channels end");
        }

        private static async Task<uint> SpawnHeldCreatureAsync(EngineTestContext ctx, float xOffset, float yOffset)
        {
            var creature = ctx.SpawnCreature(CreatureResref, xOffset, yOffset);
            await ctx.WaitFrameAsync();
            ctx.SuppressNPCNaturalRegen(creature);
            ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), creature, 600f);
            return creature;
        }

        private static async Task JoinPartyAsync(EngineTestContext ctx, uint master, uint henchman)
        {
            AssignCommand(master, () => AddHenchman(master, henchman));
            await ctx.WaitUntilAsync(() => Party.IsInParty(master, henchman), 5f, "the henchman to join the party");
        }

        private static async Task StartChannelAsync(EngineTestContext ctx, uint channeler, int damageReductionPercent)
        {
            await ctx.ExecuteInCreatureContextAsync(channeler, () =>
                StatusEffectApplication.ApplyStatusEffect(channeler, channeler, new ShieldWallChannelStatusEffect(damageReductionPercent), 30f));
            ctx.Assert(StatusEffect.HasStatusEffect<ShieldWallChannelStatusEffect>(channeler), "the channel starts");
        }

        private static void MoveTo(EngineTestContext ctx, uint creature, float xOffset, float yOffset)
        {
            ObjectPlugin.SetPosition(creature, GetPositionFromLocation(ctx.GetArenaLocation(xOffset, yOffset)));
        }

        private static bool HasShieldWall(uint creature)
        {
            return StatusEffect.HasStatusEffect<ShieldWallStatusEffect>(creature);
        }

        private static void AssertCoveredBy(EngineTestContext ctx, uint creature, uint channeler, int percent, string label)
        {
            var wall = StatusEffect.GetStatusEffect<ShieldWallStatusEffect>(creature);
            ctx.Assert(wall != null, $"{label} has Shield Wall");
            ctx.AssertEqual(channeler, wall.Source, $"{label}'s Shield Wall source");
            ctx.AssertEqual(percent, wall.DamageReductionPercent, $"{label}'s Shield Wall reduction");
        }
    }
}
