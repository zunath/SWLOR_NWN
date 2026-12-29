using System.Threading.Tasks;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Area;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class GasTrapEngineTests
    {
        private const string LastingPenaltyTag = "GAS_TRAP_TEST_TAGGED";

        [EngineTest("Stock gas trap clouds apply timed, treatable Poison instead of permanent Vitality loss", Category = "GasTrap", TimeoutSeconds = 120f)]
        public static async Task GasCloudsApplyStatusPoison(EngineTestContext ctx)
        {
            var scripts = new[]
            {
                ScriptName.OnMinorGasTrapCloud, ScriptName.OnAverageGasTrapCloud,
                ScriptName.OnStrongGasTrapCloud, ScriptName.OnDeadlyGasTrapCloud
            };
            foreach (var script in scripts)
            {
                var target = await SpawnTargetAsync(ctx);
                var vitality = GetAbilityScore(target, AbilityType.Vitality);

                // The same cloud the stock trap scripts create.
                ApplyEffectAtLocation(DurationType.Temporary,
                    EffectAreaOfEffect(AreaOfEffect.FogAcid, script, "****", "****"), GetLocation(target), 12f);
                await ctx.WaitUntilAsync(() => StatusEffect.HasStatusEffect(target, typeof(PoisonStatusEffect)), 10f, $"{script} poisons");

                ctx.AssertEqual(vitality, GetAbilityScore(target, AbilityType.Vitality), $"{script} leaves Vitality alone");
                ctx.AssertEqual(0, CountEffects(target, EffectTypeScript.AbilityDecrease), $"{script} ability decreases");
                ctx.AssertEqual(0, CountEffects(target, EffectTypeScript.Poison), $"{script} native poison");
                var remaining = StatusEffect.GetEffectDuration(target, typeof(PoisonStatusEffect));
                ctx.Assert(remaining > 0 && remaining <= GasTrap.PoisonDurationSeconds + 6f, $"{script} poison is timed: {remaining}s");

                StatusEffect.RemoveCleanseableStatusEffects(target, StatusEffectCleanseType.TreatmentKit2, false);
                ctx.Assert(!StatusEffect.HasStatusEffect(target, typeof(PoisonStatusEffect)), $"a Treatment Kit cures {script}");
                DestroyObject(target);
                await ctx.WaitFrameAsync();
            }
        }

        [EngineTest("Gas trap Poison expires by itself", Category = "GasTrap", TimeoutSeconds = 90f)]
        public static async Task GasPoisonExpires(EngineTestContext ctx)
        {
            var target = await SpawnTargetAsync(ctx);
            var health = GetCurrentHitPoints(target);
            ApplyEffectAtLocation(DurationType.Temporary,
                EffectAreaOfEffect(AreaOfEffect.FogAcid, ScriptName.OnDeadlyGasTrapCloud, "****", "****"), GetLocation(target), 12f);

            await ctx.WaitUntilAsync(() => StatusEffect.HasStatusEffect(target, typeof(PoisonStatusEffect)), 10f, "gas poisons");
            await ctx.WaitUntilAsync(() => GetCurrentHitPoints(target) < health, 15f, "Poison deals damage");
            await ctx.WaitUntilAsync(() => !StatusEffect.HasStatusEffect(target, typeof(PoisonStatusEffect)), 45f, "Poison expires");
            ctx.AssertEqual(0, CountEffects(target, EffectTypeScript.AbilityDecrease), "ability decreases after expiry");
        }

        [EngineTest("Login cleanup removes native poison drain and keeps tagged and timed penalties", Category = "GasTrap", TimeoutSeconds = 60f)]
        public static async Task CleanupRemovesNativeDrain(EngineTestContext ctx)
        {
            var target = await SpawnTargetAsync(ctx);
            var vitality = GetAbilityScore(target, AbilityType.Vitality);
            ApplyEffectToObject(DurationType.Permanent, EffectAbilityDecrease(AbilityType.Vitality, 2), target);
            ApplyEffectToObject(DurationType.Permanent, EffectAbilityDecrease(AbilityType.Vitality, 1), target);
            ApplyEffectToObject(DurationType.Permanent,
                TagEffect(EffectAbilityDecrease(AbilityType.Might, 1), LastingPenaltyTag), target);
            ApplyEffectToObject(DurationType.Temporary, EffectAbilityDecrease(AbilityType.Agility, 1), target, 60f);
            await ctx.WaitFrameAsync();
            ctx.AssertEqual(vitality - 3, GetAbilityScore(target, AbilityType.Vitality), "drained Vitality");

            PlayerTemporaryEffects.RemovePermanentNativeAfflictions(target);
            await ctx.WaitFrameAsync();

            ctx.AssertEqual(vitality, GetAbilityScore(target, AbilityType.Vitality), "restored Vitality");
            ctx.AssertEqual(2, CountEffects(target, EffectTypeScript.AbilityDecrease), "tagged and timed penalties");
        }

        private static async Task<uint> SpawnTargetAsync(EngineTestContext ctx)
        {
            var target = ctx.SpawnCreature("nw_rat001", 5f);
            await ctx.DelaySecondsAsync(1f);
            ctx.SuppressNPCNaturalRegen(target);
            Stat.SetNPCMaxHitPoints(target, 1000, true);
            ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), target, 120f);
            return target;
        }

        private static int CountEffects(uint creature, EffectTypeScript type)
        {
            var count = 0;
            for (var effect = GetFirstEffect(creature); GetIsEffectValid(effect); effect = GetNextEffect(creature))
            {
                if (GetEffectType(effect) == type)
                    count++;
            }

            return count;
        }
    }
}
