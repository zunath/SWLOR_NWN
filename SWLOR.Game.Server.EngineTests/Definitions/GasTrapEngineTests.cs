using System.Threading.Tasks;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.StatService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Area;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class GasTrapEngineTests
    {
        // A literal, so a change to the production duration fails here.
        private const float ExpectedPoisonSeconds = 30f;
        private const int PoisonDefensePenalty = 2;
        private const int OtherDefensePenalty = 3;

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

                // The sprung trap runs its stock script from traps.2da, and that script creates the cloud and names the cloud's script.
                var trapLocation = ctx.GetArenaLocation(6f);
                var trap = CreateTrapAtLocation(type, trapLocation);
                ctx.Track(trap);
                // At the arena's default AI level the creature stops at the obstacle in front of the trap instead of walking around it.
                SetAILevel(target, AILevel.High);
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
                ctx.Log($"{type}: made a cloud running {cloudScript}, {remaining:F1}s of Poison");

                DestroyObject(trap);
                await RemoveCloudAsync(ctx, cloud);
                DestroyObject(target);
                await ctx.WaitFrameAsync();
            }
        }

        [EngineTest("The trapped door in the Veles sewers applies timed, treatable Poison", Category = "GasTrap", TimeoutSeconds = 60f)]
        public static async Task VelesSewerDoorAppliesStatusPoison(EngineTestContext ctx)
        {
            var area = ctx.CreateInstancedArea("veles_sewers");
            await ctx.WaitFrameAsync();
            var door = GetFirstObjectInArea(area);
            while (GetIsObjectValid(door) && !(GetObjectType(door) == ObjectType.Door && GetIsTrapped(door)))
                door = GetNextObjectInArea(area);
            ctx.AssertEqual(TrapBaseType.DeadlyGas, GetTrapBaseType(door), "the door's trap");

            var target = await SpawnTargetAsync(ctx, 0f);
            var vitality = GetAbilityScore(target, AbilityType.Vitality);
            SetAILevel(target, AILevel.High);
            var position = GetPosition(door);
            position.Y += 4f;
            AssignCommand(target, () => ActionJumpToLocation(Location(area, position, 0f)));
            await ctx.WaitUntilAsync(() => GetArea(target) == area, 10f, "the creature reaches the sewers");
            SetLocked(door, false);
            AssignCommand(target, () => ActionOpenDoor(door));

            await ctx.WaitUntilAsync(() => IsPoisoned(target), 15f, "opening the door poisons");
            ctx.Assert(!GetIsTrapped(door), "the trap went off");
            ctx.AssertEqual(vitality, GetAbilityScore(target, AbilityType.Vitality), "Vitality");
            ctx.AssertEqual(0, CountEffects(target, EffectTypeScript.AbilityDecrease), "ability decreases");
            ctx.AssertEqual(0, CountEffects(target, EffectTypeScript.Poison), "native poison");

            StatusEffect.RemoveCleanseableStatusEffects(target, StatusEffectCleanseType.TreatmentKit2, false);
            ctx.Assert(!IsPoisoned(target), "a Treatment Kit cures it");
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
            var normalDefense = Stat.GetStatAdjustment(target, StatType.Defense);
            await CreateCloudAsync(ctx, target, 12f);

            await ctx.WaitUntilAsync(() => IsPoisoned(target), 10f, "gas poisons");
            var started = DateTime.UtcNow;
            await ctx.WaitUntilAsync(() => GetCurrentHitPoints(target) < health, 15f, "Poison deals damage");
            await ctx.WaitUntilAsync(() => Stat.GetStatAdjustment(target, StatType.Defense) == normalDefense - PoisonDefensePenalty,
                5f, "the damaging tick lowers Defense");
            await ctx.WaitUntilAsync(() => !IsPoisoned(target), 45f, "Poison expires");
            var elapsed = (DateTime.UtcNow - started).TotalSeconds;
            ctx.Assert(elapsed >= ExpectedPoisonSeconds - 2f && elapsed <= ExpectedPoisonSeconds + 8f,
                $"Poison lasted {elapsed:F1}s");
            ctx.AssertEqual(0, CountEffects(target, EffectTypeScript.AbilityDecrease), "ability decreases after expiry");
            ctx.Assert(!StatusEffect.HasStatusEffect(target, typeof(PoisonDefensePenaltyStatusEffect)), "no Defense penalty outlives the Poison");
            ctx.AssertEqual(normalDefense, Stat.GetStatAdjustment(target, StatType.Defense), "Defense after expiry");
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

        [EngineTest("Poison Resistance changes the duration of gas Poison like an enemy's Poison", Category = "GasTrap", TimeoutSeconds = 90f)]
        public static async Task ResistanceChangesDuration(EngineTestContext ctx)
        {
            var enemy = await SpawnTargetAsync(ctx, -12f);
            ChangeToStandardFaction(enemy, StandardFaction.Hostile);
            foreach (var (resistance, expectedSeconds) in new[] { (50, 12f), (-40, 42f) })
            {
                var gassed = await SpawnTargetAsync(ctx, 5f);
                var poisonedByEnemy = await SpawnTargetAsync(ctx, -6f);
                foreach (var creature in new[] { gassed, poisonedByEnemy })
                {
                    var effect = new Antitoxin1StatusEffect();
                    effect.StatGroup.Resists[ResistanceType.Poison] = resistance;
                    ctx.Assert(StatusEffect.ApplyStatusEffect(creature, creature, effect, 80f), "the resistance applies");
                    ctx.AssertEqual(resistance, Resistance.GetResistance(creature, ResistanceType.Poison), "Poison Resistance");
                }

                ctx.Assert(GetIsReactionTypeHostile(poisonedByEnemy, enemy), "the enemy is hostile");
                ctx.Assert(StatusEffect.ApplyStatusEffect(enemy, poisonedByEnemy, typeof(PoisonStatusEffect), ExpectedPoisonSeconds), "the enemy poisons");
                var enemySeconds = RemainingPoison(poisonedByEnemy);
                var cloud = await CreateCloudAsync(ctx, gassed, 12f);
                await ctx.WaitUntilAsync(() => IsPoisoned(gassed), 10f, "gas poisons");
                var gasSeconds = RemainingPoison(gassed);

                ctx.Assert(enemySeconds > expectedSeconds - 2f && enemySeconds <= expectedSeconds,
                    $"an enemy's Poison lasts {expectedSeconds}s at {resistance} resistance, {enemySeconds}s left");
                ctx.Assert(gasSeconds > expectedSeconds - 2f && gasSeconds <= expectedSeconds,
                    $"gas Poison lasts {expectedSeconds}s at {resistance} resistance, {gasSeconds}s left");

                await RemoveCloudAsync(ctx, cloud);
                DestroyObject(gassed);
                DestroyObject(poisonedByEnemy);
                await ctx.WaitFrameAsync();
            }
        }

        [EngineTest("A replaced Poison keeps one Defense penalty, and the cure removes it whoever applied it", Category = "GasTrap", TimeoutSeconds = 180f)]
        public static async Task CureRemovesPenaltyFromEarlierSource(EngineTestContext ctx)
        {
            var firstEnemy = await SpawnTargetAsync(ctx, -12f);
            var secondEnemy = await SpawnTargetAsync(ctx, -14f);
            foreach (var (replacedByGas, cureAfterTick) in new[] { (true, false), (true, true), (false, false), (false, true) })
            {
                var scenario = $"replaced by gas: {replacedByGas}, cured after the next tick: {cureAfterTick}";
                var target = await SpawnTargetAsync(ctx, 5f);
                var normalDefense = Stat.GetStatAdjustment(target, StatType.Defense);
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

                if (cureAfterTick)
                {
                    var newSource = replacedByGas ? GetArea(target) : secondEnemy;
                    await ctx.WaitUntilAsync(() => StatusEffect.HasStatusEffect(target, typeof(PoisonDefensePenaltyStatusEffect), newSource),
                        15f, "the new Poison ticks");
                }

                ctx.AssertEqual(normalDefense - PoisonDefensePenalty, Stat.GetStatAdjustment(target, StatType.Defense), $"one Defense penalty ({scenario})");

                // Defense lost to anything else must survive the cure.
                TemporaryStatModifier.Add(target, StatType.Defense, -OtherDefensePenalty, 60f);
                var other = new WeakenedStatusEffect();
                other.StatGroup.Stats[StatType.Defense] = -OtherDefensePenalty;
                ctx.Assert(StatusEffect.ApplyStatusEffect(secondEnemy, target, other, 60f), "an unrelated effect lowers Defense");
                ctx.AssertEqual(normalDefense - PoisonDefensePenalty - 2 * OtherDefensePenalty,
                    Stat.GetStatAdjustment(target, StatType.Defense), $"Defense before the cure ({scenario})");

                StatusEffect.RemoveCleanseableStatusEffects(target, StatusEffectCleanseType.TreatmentKit2, false);
                ctx.Assert(!IsPoisoned(target), "Poison is cured");
                ctx.Assert(!StatusEffect.HasStatusEffect(target, typeof(PoisonDefensePenaltyStatusEffect)), $"no Defense penalty outlives the cure ({scenario})");
                ctx.AssertEqual(normalDefense - 2 * OtherDefensePenalty, Stat.GetStatAdjustment(target, StatType.Defense), $"the other Defense penalties stay ({scenario})");

                if (replacedByGas)
                    await RemoveCloudAsync(ctx, cloud);
                DestroyObject(target);
                await ctx.WaitFrameAsync();
            }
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

        private static async Task RemoveCloudAsync(EngineTestContext ctx, uint cloud)
        {
            DestroyObject(cloud);
            await ctx.WaitUntilAsync(() => !GetIsObjectValid(cloud), 5f, "the cloud is gone");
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
                var script = GetEventScript(aoe, EventScript.AreaOfEffect_OnObjectEnter);
                if (script.StartsWith("NW_T1_Gas", StringComparison.OrdinalIgnoreCase) && script.EndsWith("C1", StringComparison.OrdinalIgnoreCase))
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
