using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.StatService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class EpicenterSunderEngineTests
    {
        [EngineTest("Epicenter inflicts a 30 s Sunder and never shortens an existing one", Category = "StatusEffect", TimeoutSeconds = 30f)]
        public static async Task EpicenterSunderLastsThirtySeconds(EngineTestContext ctx)
        {
            var caster = ctx.SpawnCreature("nw_bandit001");
            var freshTarget = ctx.SpawnCreature("nw_rat001", 2f);
            var sunderedTarget = ctx.SpawnCreature("nw_rat001", 3f);
            await ctx.WaitFrameAsync();
            ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), caster, 60f);
            foreach (var enemy in new[] { freshTarget, sunderedTarget })
            {
                SetCommandable(false, enemy);
                ctx.SuppressNPCNaturalRegen(enemy);
                Stat.SetNPCMaxHitPoints(enemy, 1000, true);
                ctx.MakeHostile(enemy);
            }

            ctx.Assert(StatusEffect.ApplyStatusEffect(caster, sunderedTarget, new SunderStatusEffect(), 30f),
                "setup Sunder must apply");
            var epicenter = Ability.GetAbilityDetail(FeatType.Epicenter1);
            Combat.SetAbilityHitResolutionOverride(true);
            try
            {
                Ability.BeginAbilityImpact(caster, epicenter);
                try
                {
                    await ctx.ExecuteInCreatureContextAsync(caster,
                        () => epicenter.ImpactAction(caster, caster, 1, GetLocation(caster)));
                }
                finally
                {
                    Ability.EndAbilityImpact(caster);
                }
            }
            finally
            {
                Combat.SetAbilityHitResolutionOverride(null);
            }

            var now = DateTime.UtcNow;
            foreach (var (target, label) in new[] { (freshTarget, "fresh"), (sunderedTarget, "already Sundered") })
            {
                var sunder = StatusEffect.GetStatusEffect<SunderStatusEffect>(target);
                ctx.Assert(sunder != null, $"Epicenter leaves the {label} target Sundered");
                var remaining = sunder.GetRemainingDurationSeconds(now);
                ctx.Log($"{label} target: Sunder {remaining:0.0} s remaining after Epicenter.");
                ctx.Assert(remaining > 25f,
                    $"the {label} target's Sunder lasts about 30 s, not the Knockdown's 6 s");
            }

            var knockdown = StatusEffect.GetStatusEffect<KnockdownStatusEffect>(freshTarget);
            ctx.Assert(knockdown != null, "Epicenter knocks the fresh target down");
            ctx.Assert(knockdown.GetRemainingDurationSeconds(now) <= 6.5f, "Knockdown keeps its 6 s duration");
        }
    }
}
