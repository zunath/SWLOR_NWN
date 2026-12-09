using System.Threading.Tasks;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class AngerShieldEngineTests
    {
        [EngineTest("Anger II's shield lasts the 30 seconds its description promises", Category = "BeastShield", TimeoutSeconds = 50f)]
        public static async Task AngerShieldLastsThirtySeconds(EngineTestContext ctx)
        {
            var beast = ctx.SpawnCreature("nw_bandit001");
            var enemy = ctx.SpawnCreature("nw_rat001", 2f);
            await ctx.WaitFrameAsync();
            ctx.SuppressNPCNaturalRegen(beast);
            CreatureStat.SetNPCMaxHitPoints(beast, 1000, true);
            ctx.MakeHostile(enemy);
            ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), enemy, 60f);

            var anger = AbilityCatalog.GetAbilityDetail(FeatType.Anger2);
            AbilityImpactLifecycle.BeginAbilityImpact(beast, anger);
            try
            {
                anger.ImpactAction(beast, enemy, 2, GetLocation(enemy));
            }
            finally
            {
                AbilityImpactLifecycle.EndAbilityImpact(beast);
            }

            // 68 HP plus 3.75% of 1000 = 105.5, rounded up.
            ctx.AssertEqual(106, TemporaryHitPointEffectsService.GetRemaining(beast, "ANGER"), "Anger II grants its shield");
            await ctx.DelaySecondsAsync(20f);
            ctx.Assert(TemporaryHitPointEffectsService.GetRemaining(beast, "ANGER") > 0, "the shield outlasts the old 12 seconds");
            await ctx.WaitUntilAsync(() => TemporaryHitPointEffectsService.GetRemaining(beast, "ANGER") == 0, 15f,
                "the shield to expire at 30 seconds");
        }
    }
}
