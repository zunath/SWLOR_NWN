using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class TemporaryHitPointCapEngineTests
    {
        [EngineTest("Temporary HP from every source tops out at half of maximum HP", Category = "StatusEffect", TimeoutSeconds = 20f)]
        public static async Task PoolsShareOneCap(EngineTestContext ctx)
        {
            var target = ctx.SpawnCreature("nw_rat001");
            await ctx.WaitFrameAsync();
            CreatureStat.SetNPCMaxHitPoints(target, 1000, true);
            ctx.AssertEqual(500, TemporaryHitPointEffectsService.GetMaximumTotal(target), "cap is half of maximum HP");

            ctx.AssertEqual(300, TemporaryHitPointEffects.ApplyFlat(target, "CAP_FIRST", 300, 60f), "first pool fits under the cap");
            ctx.AssertEqual(200, TemporaryHitPointEffects.ApplyFlat(target, "CAP_SECOND", 400, 60f), "second pool tops up to the cap");
            ctx.AssertEqual(500, TemporaryHitPointEffectsService.GetRemaining(target), "pools total the cap");
            ctx.AssertEqual(0, TemporaryHitPointEffects.ApplyFlat(target, "CAP_THIRD", 50, 60f), "a full cap grants nothing");
            ctx.AssertEqual(500, TemporaryHitPointEffectsService.GetRemaining(target), "a refused grant adds nothing");

            ctx.AssertEqual(300, TemporaryHitPointEffects.ApplyFlat(target, "CAP_FIRST", 450, 60f),
                "a replaced pool is measured without its own old amount");
            ctx.AssertEqual(500, TemporaryHitPointEffectsService.GetRemaining(target), "replacement keeps the total at the cap");

            AssignCommand(target, () => ApplyEffectToObject(DurationType.Instant, EffectDamage(100), target));
            await ctx.WaitUntilAsync(() => TemporaryHitPointEffectsService.GetRemaining(target) == 400,
                3f, "absorbed damage to open room under the cap");
            ctx.AssertEqual(100, TemporaryHitPointEffects.ApplyFlat(target, "CAP_THIRD", 250, 60f), "spent shields make room again");
        }

        [EngineTest("Temporary HP is trimmed back under the cap when maximum HP drops", Category = "StatusEffect", TimeoutSeconds = 20f)]
        public static async Task PoolsTrimWhenMaximumHitPointsDrop(EngineTestContext ctx)
        {
            var target = ctx.SpawnCreature("nw_rat001");
            await ctx.WaitFrameAsync();
            CreatureStat.SetNPCMaxHitPoints(target, 1000, true);
            TemporaryHitPointEffects.ApplyFlatFromSource(target, target, "TRIM_SHORT", 200, 20f);
            TemporaryHitPointEffects.ApplyFlatFromSource(target, target, "TRIM_LONG", 300, 60f);
            ctx.AssertEqual(500, TemporaryHitPointEffectsService.GetRemaining(target), "pools fill the cap");

            CreatureStat.SetNPCMaxHitPoints(target, 600);
            // The cap is enforced by the limit check that runs once the change settles.
            await ctx.WaitUntilAsync(() => TemporaryHitPointEffectsService.GetRemaining(target) == 300, 2f, "pools to shrink to the new cap");
            ctx.Assert(!TemporaryHitPointEffectsService.IsActivePoolFromSource(target, "TRIM_SHORT", target), "the pool ending soonest is trimmed first");
            ctx.Assert(TemporaryHitPointEffectsService.IsActivePoolFromSource(target, "TRIM_LONG", target), "the longer pool keeps its source");

            AssignCommand(target, () => ApplyEffectToObject(DurationType.Instant, EffectDamage(100), target));
            await ctx.WaitUntilAsync(() => TemporaryHitPointEffectsService.GetRemaining(target) == 200,
                3f, "the trimmed pool to keep absorbing damage");
        }

        [EngineTest("A Vitality penalty trims temporary HP on any creature", Category = "StatusEffect", TimeoutSeconds = 20f)]
        public static async Task VitalityPenaltyTrimsPools(EngineTestContext ctx)
        {
            var target = ctx.SpawnCreature("nw_bandit001");
            await ctx.WaitFrameAsync();
            CreatureStat.SetNPCMaxHitPoints(target, 1000, true);
            TemporaryHitPointEffects.ApplyFlat(target, "TRIM_VITALITY", 500, 60f);
            ctx.AssertEqual(500, TemporaryHitPointEffectsService.GetRemaining(target), "the pool fills the cap");

            StatusEffectApplication.ApplyStatusEffect(target, target, typeof(DiseaseVitalityPenaltyStatusEffect), 30f);
            ctx.Assert(GetMaxHitPoints(target) < 1000, $"the penalty lowers max HP (now {GetMaxHitPoints(target)})");
            await ctx.WaitUntilAsync(
                () => TemporaryHitPointEffectsService.GetRemaining(target) == TemporaryHitPointEffectsService.GetMaximumTotal(target),
                2f,
                "the pool to be trimmed to the lowered cap once the penalty lands");
        }

        [EngineTest("A Vitality buff wearing off trims temporary HP back under the cap", Category = "StatusEffect", TimeoutSeconds = 30f)]
        public static async Task VitalityBuffExpiryTrimsPools(EngineTestContext ctx)
        {
            var target = ctx.SpawnCreature("nw_bandit001");
            await ctx.WaitFrameAsync();
            CreatureStat.SetNPCMaxHitPoints(target, 1000, true);

            // Food with Vitality and no flat HP: its own Remove does nothing, so the trim has to come from the status removal.
            StatusEffectApplication.ApplyStatusEffect(target, target, new FoodStatusEffect(new FoodEffectData { Vitality = 10 }), 3f);
            await ctx.WaitUntilAsync(() => GetMaxHitPoints(target) > 1000, 2f, "the Vitality food to raise max HP");
            var raisedMaximum = GetMaxHitPoints(target);
            var raisedCap = TemporaryHitPointEffectsService.GetMaximumTotal(target);
            TemporaryHitPointEffects.ApplyFlat(target, "TRIM_VITALITY_EXPIRY", raisedCap, 60f);
            ctx.AssertEqual(raisedCap, TemporaryHitPointEffectsService.GetRemaining(target), "the pool fills the raised cap");

            await ctx.WaitUntilAsync(() => !StatusEffect.HasStatusEffect<FoodStatusEffect>(target), 6f, "the food to wear off");
            // The max HP recalculation follows the removal a frame or more later, longer under load.
            await ctx.WaitUntilAsync(() => GetMaxHitPoints(target) < raisedMaximum, 6f,
                $"max HP to drop when the food wears off (raised to {raisedMaximum}, now {GetMaxHitPoints(target)})");
            // Well inside the 6-second heartbeat that would otherwise catch it.
            await ctx.WaitUntilAsync(
                () => TemporaryHitPointEffectsService.GetRemaining(target) == TemporaryHitPointEffectsService.GetMaximumTotal(target),
                1f,
                "the pool to be trimmed to the lowered cap once the buff wears off");
            ctx.Assert(TemporaryHitPointEffectsService.GetRemaining(target) < raisedCap, "the trim removed temporary HP");
        }

        [EngineTest("A status effect tracking a trimmed pool is told about the trim", Category = "StatusEffect", TimeoutSeconds = 20f)]
        public static async Task PoolTrackersFollowTrims(EngineTestContext ctx)
        {
            var target = ctx.SpawnCreature("nw_rat001");
            await ctx.WaitFrameAsync();
            CreatureStat.SetNPCMaxHitPoints(target, 1000, true);
            TemporaryHitPointEffects.ApplyFlat(target, "TRIM_OTHER", 200, 60f);
            TemporaryHitPointEffects.ApplyFlat(target, TemporaryHitPointEffectKey.GuardiansResolve, 300, 20f);
            StatusEffectApplication.ApplyStatusEffect(target, target, new GuardiansResolveStatusEffect(300,
                TemporaryHitPointEffectsService.GetGrantGeneration(target, TemporaryHitPointEffectKey.GuardiansResolve)), 20f);
            await ctx.WaitUntilAsync(() => StatusEffect.HasStatusEffect<GuardiansResolveStatusEffect>(target),
                5f, "Guardian's Resolve to apply");

            CreatureStat.SetNPCMaxHitPoints(target, 400);
            await ctx.WaitUntilAsync(() => TemporaryHitPointEffectsService.GetRemaining(target) == 200, 2f,
                "the Guardian's Resolve pool, which ends soonest, to be trimmed away");
            ctx.Assert(!StatusEffect.HasStatusEffect<GuardiansResolveStatusEffect>(target),
                "Guardian's Resolve ends with its pool instead of healing for shield it no longer has");
        }
    }
}
