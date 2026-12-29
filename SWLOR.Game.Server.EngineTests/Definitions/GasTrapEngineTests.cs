using System.Threading.Tasks;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Area;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class GasTrapEngineTests
    {
        private const string LastingPenaltyTag = "GAS_TRAP_TEST_TAGGED";

        [EngineTest("Stock gas traps apply timed, treatable Poison instead of permanent Vitality loss", Category = "GasTrap", TimeoutSeconds = 180f)]
        public static async Task StockTrapsApplyStatusPoison(EngineTestContext ctx)
        {
            var traps = new[]
            {
                (Type: TrapBaseType.MinorGas, CloudScript: ScriptName.OnMinorGasTrapCloud),
                (Type: TrapBaseType.AverageGas, CloudScript: ScriptName.OnAverageGasTrapCloud),
                (Type: TrapBaseType.StrongGas, CloudScript: ScriptName.OnStrongGasTrapCloud),
                (Type: TrapBaseType.DeadlyGas, CloudScript: ScriptName.OnDeadlyGasTrapCloud)
            };
            foreach (var (type, cloudScript) in traps)
            {
                var target = await SpawnTargetAsync(ctx, 0f);
                var vitality = GetAbilityScore(target, AbilityType.Vitality);
                ctx.Assert(!GetIsObjectValid(FindCloud(target)), $"no cloud is left before {type}");

                // The trap runs its stock script from traps.2da, and that script names the cloud script.
                var trapLocation = ctx.GetArenaLocation(6f);
                var trap = CreateTrapAtLocation(type, trapLocation);
                ctx.Track(trap);
                AssignCommand(target, () => ActionForceMoveToLocation(trapLocation, true));
                await ctx.WaitUntilAsync(() => GetIsObjectValid(FindCloud(target)), 15f, $"{type} creates its cloud");
                var cloud = FindCloud(target);
                ctx.AssertEqual(cloudScript, GetEventScript(cloud, EventScript.AreaOfEffect_OnObjectEnter), $"{type} cloud script");

                await ctx.WaitUntilAsync(() => IsPoisoned(target), 10f, $"{type} poisons");
                var remaining = RemainingPoison(target);
                ctx.Assert(remaining > GasTrap.PoisonDurationSeconds - 2f && remaining <= GasTrap.PoisonDurationSeconds,
                    $"{type} poison lasts {GasTrap.PoisonDurationSeconds}s, {remaining}s left on arrival");
                ctx.AssertEqual(vitality, GetAbilityScore(target, AbilityType.Vitality), $"{type} leaves Vitality alone");
                ctx.AssertEqual(0, CountEffects(target, EffectTypeScript.AbilityDecrease), $"{type} ability decreases");
                ctx.AssertEqual(0, CountEffects(target, EffectTypeScript.Poison), $"{type} native poison");

                StatusEffect.RemoveCleanseableStatusEffects(target, StatusEffectCleanseType.TreatmentKit2, false);
                ctx.Assert(!IsPoisoned(target), $"a Treatment Kit cures {type}");
                ctx.Log($"{type}: cloud script {cloudScript}, {remaining:F1}s of Poison");

                DestroyObject(trap);
                DestroyObject(cloud);
                await ctx.WaitUntilAsync(() => !GetIsObjectValid(cloud), 5f, $"{type} cloud is gone");
                DestroyObject(target);
                await ctx.WaitFrameAsync();
            }
        }

        [EngineTest("Entering a gas cloud poisons only the creature that enters", Category = "GasTrap", TimeoutSeconds = 90f)]
        public static async Task EntryLeavesOccupantsAlone(EngineTestContext ctx)
        {
            var cured = await SpawnTargetAsync(ctx, 5f);
            var occupant = await SpawnTargetAsync(ctx, 6f);
            var entrant = await SpawnTargetAsync(ctx, -12f);
            ApplyEffectAtLocation(DurationType.Temporary,
                EffectAreaOfEffect(AreaOfEffect.FogAcid, ScriptName.OnDeadlyGasTrapCloud, "****", "****"), GetLocation(cured), 40f);
            await ctx.WaitUntilAsync(() => IsPoisoned(cured) && IsPoisoned(occupant), 10f, "both occupants are poisoned");
            ctx.Assert(!IsPoisoned(entrant), "the entrant starts outside the cloud");

            StatusEffect.RemoveCleanseableStatusEffects(cured, StatusEffectCleanseType.TreatmentKit2, false);
            var occupantPoison = StatusEffect.GetStatusEffect(occupant, typeof(PoisonStatusEffect));
            // Longer than an area effect heartbeat: staying inside gives no further dose.
            await ctx.DelaySecondsAsync(8f);
            ctx.Assert(!IsPoisoned(cured), "a cured creature stays cured while it remains inside");
            var expected = RemainingPoison(occupant);

            var destination = GetLocation(cured);
            AssignCommand(entrant, () => ActionForceMoveToLocation(destination, true));
            await ctx.WaitUntilAsync(() => IsPoisoned(entrant), 15f, "the entrant is poisoned");
            await ctx.WaitFrameAsync();

            ctx.Assert(!IsPoisoned(cured), "another entry does not poison the cured creature again");
            ctx.Assert(ReferenceEquals(occupantPoison, StatusEffect.GetStatusEffect(occupant, typeof(PoisonStatusEffect))) &&
                       RemainingPoison(occupant) <= expected, "another entry does not restart the occupant's Poison");
        }

        [EngineTest("Gas trap Poison damages, then expires by itself on time", Category = "GasTrap", TimeoutSeconds = 90f)]
        public static async Task GasPoisonExpires(EngineTestContext ctx)
        {
            var target = await SpawnTargetAsync(ctx, 5f);
            var health = GetCurrentHitPoints(target);
            ApplyEffectAtLocation(DurationType.Temporary,
                EffectAreaOfEffect(AreaOfEffect.FogAcid, ScriptName.OnDeadlyGasTrapCloud, "****", "****"), GetLocation(target), 12f);

            await ctx.WaitUntilAsync(() => IsPoisoned(target), 10f, "gas poisons");
            var started = DateTime.UtcNow;
            await ctx.WaitUntilAsync(() => GetCurrentHitPoints(target) < health, 15f, "Poison deals damage");
            await ctx.WaitUntilAsync(() => !IsPoisoned(target), 45f, "Poison expires");
            var elapsed = (DateTime.UtcNow - started).TotalSeconds;
            ctx.Assert(elapsed >= GasTrap.PoisonDurationSeconds - 2f && elapsed <= GasTrap.PoisonDurationSeconds + 8f,
                $"Poison lasted {elapsed:F1}s");
            ctx.AssertEqual(0, CountEffects(target, EffectTypeScript.AbilityDecrease), "ability decreases after expiry");
        }

        [EngineTest("Login cleanup removes native poison drain and keeps tagged and timed penalties", Category = "GasTrap", TimeoutSeconds = 60f)]
        public static async Task CleanupRemovesNativeDrain(EngineTestContext ctx)
        {
            var target = await SpawnTargetAsync(ctx, 5f);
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

        private static async Task<uint> SpawnTargetAsync(EngineTestContext ctx, float xOffset)
        {
            var target = ctx.SpawnCreature("nw_rat001", xOffset);
            await ctx.DelaySecondsAsync(1f);
            ctx.SuppressNPCNaturalRegen(target);
            Stat.SetNPCMaxHitPoints(target, 1000, true);
            // An enemy of the Hostile-faction traps that does nothing on its own.
            ChangeToStandardFaction(target, StandardFaction.Commoner);
            foreach (var script in new[]
                     {
                         EventScript.Creature_OnHeartbeat, EventScript.Creature_OnNotice, EventScript.Creature_OnDamaged,
                         EventScript.Creature_OnEndCombatRound
                     })
            {
                SetEventScript(target, script, string.Empty);
            }
            AssignCommand(target, () => ClearAllActions());
            return target;
        }

        private static bool IsPoisoned(uint creature) => StatusEffect.HasStatusEffect(creature, typeof(PoisonStatusEffect));

        private static double RemainingPoison(uint creature) =>
            StatusEffect.GetStatusEffect(creature, typeof(PoisonStatusEffect)).GetRemainingDurationSeconds(DateTime.UtcNow);

        private static uint FindCloud(uint creature)
        {
            for (var n = 1; ; n++)
            {
                var aoe = GetNearestObject(ObjectType.AreaOfEffect, creature, n);
                if (!GetIsObjectValid(aoe) || GetDistanceBetween(aoe, creature) > 30f)
                    return OBJECT_INVALID;
                if (GetEventScript(aoe, EventScript.AreaOfEffect_OnObjectEnter).StartsWith("NW_T1_Gas", StringComparison.OrdinalIgnoreCase))
                    return aoe;
            }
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
