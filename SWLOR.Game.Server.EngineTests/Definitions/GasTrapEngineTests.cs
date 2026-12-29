using System.Threading.Tasks;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Area;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class GasTrapEngineTests
    {
        // A literal, so a change to the production duration fails here.
        private const float ExpectedPoisonSeconds = 30f;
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
                ctx.Track(cloud);
                ctx.AssertEqual(cloudScript, GetEventScript(cloud, EventScript.AreaOfEffect_OnObjectEnter), $"{type} cloud script");

                await ctx.WaitUntilAsync(() => IsPoisoned(target), 10f, $"{type} poisons");
                var remaining = RemainingPoison(target);
                ctx.Assert(remaining > ExpectedPoisonSeconds - 2f && remaining <= ExpectedPoisonSeconds,
                    $"{type} poison lasts {ExpectedPoisonSeconds}s, {remaining}s left on arrival");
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
            await CreateCloudAsync(ctx, cured, 40f);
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
            await CreateCloudAsync(ctx, target, 12f);

            await ctx.WaitUntilAsync(() => IsPoisoned(target), 10f, "gas poisons");
            var started = DateTime.UtcNow;
            await ctx.WaitUntilAsync(() => GetCurrentHitPoints(target) < health, 15f, "Poison deals damage");
            await ctx.WaitUntilAsync(() => !IsPoisoned(target), 45f, "Poison expires");
            var elapsed = (DateTime.UtcNow - started).TotalSeconds;
            ctx.Assert(elapsed >= ExpectedPoisonSeconds - 2f && elapsed <= ExpectedPoisonSeconds + 8f,
                $"Poison lasted {elapsed:F1}s");
            ctx.AssertEqual(0, CountEffects(target, EffectTypeScript.AbilityDecrease), "ability decreases after expiry");
        }

        [EngineTest("Gas does not poison creatures immune to poison", Category = "GasTrap", TimeoutSeconds = 60f)]
        public static async Task ImmuneCreaturesAreNotPoisoned(EngineTestContext ctx)
        {
            var native = await SpawnTargetAsync(ctx, 4f);
            var resistant = await SpawnTargetAsync(ctx, 5f);
            var ordinary = await SpawnTargetAsync(ctx, 6f);
            ApplyEffectToObject(DurationType.Permanent, EffectImmunity(ImmunityType.Poison), native);
            var immunity = new Antitoxin1StatusEffect();
            immunity.StatGroup.Resists[ResistanceType.Poison] = Resistance.MaximumResistance;
            ctx.Assert(StatusEffect.ApplyStatusEffect(resistant, resistant, immunity, 60f), "SWLOR immunity applies");
            await ctx.WaitFrameAsync();
            ctx.Assert(GetIsImmune(native, ImmunityType.Poison) && !Resistance.HasImmunity(native, ResistanceType.Poison), "native immunity only");
            ctx.Assert(!GetIsImmune(resistant, ImmunityType.Poison) && Resistance.HasImmunity(resistant, ResistanceType.Poison), "SWLOR immunity only");

            await CreateCloudAsync(ctx, resistant, 12f);
            await ctx.WaitUntilAsync(() => IsPoisoned(ordinary), 10f, "the ordinary creature is poisoned");
            await ctx.DelaySecondsAsync(2f);

            ctx.Assert(!IsPoisoned(native), "native poison immunity stops gas");
            ctx.Assert(!IsPoisoned(resistant), "full Poison Resistance stops gas");
        }

        [EngineTest("Curing a replaced Poison removes the Defense penalty its earlier source applied", Category = "GasTrap", TimeoutSeconds = 120f)]
        public static async Task CureRemovesPenaltyFromEarlierSource(EngineTestContext ctx)
        {
            var firstEnemy = await SpawnTargetAsync(ctx, -12f);
            var secondEnemy = await SpawnTargetAsync(ctx, -14f);
            foreach (var replacedByGas in new[] { true, false })
            {
                var target = await SpawnTargetAsync(ctx, 5f);
                ctx.Assert(StatusEffect.ApplyStatusEffect(firstEnemy, target, typeof(PoisonStatusEffect), 30f), "the first enemy poisons");
                await ctx.WaitUntilAsync(() => StatusEffect.HasStatusEffect(target, typeof(PoisonDefensePenaltyStatusEffect), firstEnemy),
                    15f, "the first tick lowers Defense");

                var cloud = OBJECT_INVALID;
                if (replacedByGas)
                    cloud = await CreateCloudAsync(ctx, target, 12f);
                else
                    ctx.Assert(StatusEffect.ApplyStatusEffect(secondEnemy, target, typeof(PoisonStatusEffect), 30f), "the second enemy poisons");
                await ctx.WaitUntilAsync(() => !StatusEffect.HasStatusEffect(target, typeof(PoisonStatusEffect), firstEnemy), 5f, "Poison is replaced");
                ctx.Assert(IsPoisoned(target) && StatusEffect.HasStatusEffect(target, typeof(PoisonDefensePenaltyStatusEffect), firstEnemy),
                    "the new Poison has not ticked yet, so the penalty is still the first enemy's");

                StatusEffect.RemoveCleanseableStatusEffects(target, StatusEffectCleanseType.TreatmentKit2, false);
                ctx.Assert(!IsPoisoned(target), "Poison is cured");
                ctx.Assert(!StatusEffect.HasStatusEffect(target, typeof(PoisonDefensePenaltyStatusEffect)),
                    $"no Defense penalty outlives the cure (replaced by gas: {replacedByGas})");
                DestroyObject(cloud);
                DestroyObject(target);
                await ctx.WaitFrameAsync();
            }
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

        /// <summary>Creates the cloud of the stock Deadly Gas trap script. The context removes it, so it never reaches the next test.</summary>
        private static async Task<uint> CreateCloudAsync(EngineTestContext ctx, uint creature, float seconds)
        {
            ctx.Assert(!GetIsObjectValid(FindCloud(creature)), "no earlier cloud is left");
            ApplyEffectAtLocation(DurationType.Temporary,
                EffectAreaOfEffect(AreaOfEffect.FogAcid, ScriptName.OnDeadlyGasTrapCloud, "****", "****"), GetLocation(creature), seconds);
            await ctx.WaitUntilAsync(() => GetIsObjectValid(FindCloud(creature)), 5f, "the cloud appears");
            var cloud = FindCloud(creature);
            ctx.Track(cloud);
            return cloud;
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
