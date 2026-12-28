using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// Dazed creatures cannot use skills or feats. The engine does not stop them: NPC AI starts
    /// abilities through UsePerkFeat.TryUseAbility directly, and a dazed player's hotbar feat use
    /// still reaches UsePerkFeat.UseFeat. These tests cover the server-side gate and the
    /// interruption of a cast that is already winding up.
    /// </summary>
    public static class DazedAbilityEngineTests
    {
        private const int StartingFP = 50;
        private const int StartingStamina = 50;

        [EngineTest("Dazed NPC cannot start an ability", Category = "Ability", TimeoutSeconds = 30f)]
        public static async Task DazedNpcCannotStartAbility(EngineTestContext ctx)
        {
            var npc = await SpawnCasterAsync(ctx);
            var fpBefore = Stat.GetCurrentFP(npc);

            var used = true;
            var denial = string.Empty;
            await ctx.ExecuteInCreatureContextAsync(npc, () =>
            {
                ctx.Assert(StatusEffect.ApplyStatusEffect<DazedStatusEffect>(npc, npc, 10f),
                    "Daze must land on the fixture.");
                used = UsePerkFeat.TryUseAbility(npc, npc, FeatType.Renewal1, GetLocation(npc));
                denial = Ability.GetLastActivationDenialReason();
            });

            ctx.Assert(!used, "A dazed NPC must not start an ability.");
            ctx.AssertEqual(AbilityIncapacitationPolicy.DenialMessage, denial, "Denial reason");
            await ctx.DelaySecondsAsync(2f);
            ctx.Assert(!StatusEffect.HasStatusEffect<RegenerativeHealingStatusEffect>(npc),
                "A refused ability must not apply its impact.");
            ctx.AssertEqual(fpBefore, Stat.GetCurrentFP(npc), "FP after a refused ability");
        }

        [EngineTest("Daze landing interrupts an NPC's pending cast", Category = "Ability", TimeoutSeconds = 30f)]
        public static async Task DazeInterruptsPendingCast(EngineTestContext ctx)
        {
            var npc = await SpawnCasterAsync(ctx);
            var fpBefore = Stat.GetCurrentFP(npc);

            var interruptedImmediately = false;
            await ctx.ExecuteInCreatureContextAsync(npc, () =>
            {
                ctx.Assert(UsePerkFeat.TryUseAbility(npc, npc, FeatType.Renewal1, GetLocation(npc)),
                    "Renewal must start before Daze lands.");
                ctx.Assert(!string.IsNullOrEmpty(UsePerkFeat.GetActiveAbilityActivationId(npc)),
                    "Renewal must be winding up before Daze lands.");
                ctx.Assert(StatusEffect.ApplyStatusEffect<DazedStatusEffect>(npc, npc, 10f),
                    "Daze must land on the fixture.");
                interruptedImmediately = string.IsNullOrEmpty(UsePerkFeat.GetActiveAbilityActivationId(npc));
            });
            ctx.Log($"Interrupted in the same script as the daze: {interruptedImmediately}");

            await ctx.WaitUntilAsync(
                () => string.IsNullOrEmpty(UsePerkFeat.GetActiveAbilityActivationId(npc)),
                2f,
                "Daze to interrupt the pending cast");
            await ctx.DelaySecondsAsync(2f);
            ctx.Assert(!StatusEffect.HasStatusEffect<RegenerativeHealingStatusEffect>(npc),
                "An interrupted cast must not apply its delayed impact.");
            ctx.AssertEqual(fpBefore, Stat.GetCurrentFP(npc), "FP after an interrupted cast");
        }

        [EngineTest("Native daze without a status effect also stops an NPC's abilities", Category = "Ability", TimeoutSeconds = 30f)]
        public static async Task NativeDazeInterruptsAndBlocks(EngineTestContext ctx)
        {
            var npc = await SpawnCasterAsync(ctx);
            var fpBefore = Stat.GetCurrentFP(npc);

            var usedWhileDazed = true;
            await ctx.ExecuteInCreatureContextAsync(npc, () =>
            {
                ctx.Assert(UsePerkFeat.TryUseAbility(npc, npc, FeatType.Renewal1, GetLocation(npc)),
                    "Renewal must start before Daze lands.");
                ApplyEffectToObject(DurationType.Temporary, EffectDazed(), npc, 10f);
            });

            await ctx.WaitUntilAsync(
                () => string.IsNullOrEmpty(UsePerkFeat.GetActiveAbilityActivationId(npc)),
                2f,
                "native Daze to interrupt the pending cast");
            await ctx.ExecuteInCreatureContextAsync(npc, () =>
            {
                usedWhileDazed = UsePerkFeat.TryUseAbility(npc, npc, FeatType.Renewal1, GetLocation(npc));
            });

            ctx.Assert(!usedWhileDazed, "A creature under native Daze must not start an ability.");
            await ctx.DelaySecondsAsync(2f);
            ctx.Assert(!StatusEffect.HasStatusEffect<RegenerativeHealingStatusEffect>(npc),
                "Neither cast may apply its impact.");
            ctx.AssertEqual(fpBefore, Stat.GetCurrentFP(npc), "FP after the dazed casts");
        }

        private static async Task<uint> SpawnCasterAsync(EngineTestContext ctx)
        {
            var npc = ctx.SpawnCreature("nw_rat001");
            // Spawn initialization resets the FP/STAMINA locals a frame after creation.
            await ctx.WaitFrameAsync();
            ctx.SetNPCResources(npc, StartingFP, StartingStamina);
            return npc;
        }
    }
}
