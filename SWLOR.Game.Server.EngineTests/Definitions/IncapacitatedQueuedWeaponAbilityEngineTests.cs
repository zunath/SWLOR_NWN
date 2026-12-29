using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.StatService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using DurationType = SWLOR.NWN.API.NWScript.Enum.DurationType;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using Ability = SWLOR.Game.Server.Service.Ability;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// A weapon ability queued for the next hit is cancelled when its creature is dazed, stunned,
    /// knocked down, put to sleep, paralyzed or petrified. Its basic attacks still land, and its cost
    /// and recast stay spent, the same as when a queued ability expires unused.
    /// </summary>
    public static class IncapacitatedQueuedWeaponAbilityEngineTests
    {
        private const FeatType QueuedFeat = FeatType.PathogenStrike1;
        private static readonly List<(uint Weapon, CombatDamageType Type)> _hits = new();
        private static uint _observedAttacker = OBJECT_INVALID;
        private static int _impacts;

        [NWNEventHandler(ScriptName.OnSWLORDamage)]
        public static void ObserveWeaponDamage()
        {
            if (OBJECT_SELF != _observedAttacker)
                return;
            _hits.Add((StringToObject(EventsPlugin.GetEventData("WEAPON")),
                (CombatDamageType)int.Parse(EventsPlugin.GetEventData("DAMAGE_TYPE"))));
        }

        [EngineTest("Daze cancels an NPC's queued weapon ability while its basic attacks still land", Category = "Ability", TimeoutSeconds = 60f)]
        public static Task DazeCancelsNpcQueuedAbility(EngineTestContext ctx) =>
            AssertNpcQueuedAbilityCancelled(ctx, attacker =>
                ctx.Assert(StatusEffect.ApplyStatusEffect<DazedStatusEffect>(attacker, attacker, 10f), "Daze lands on the attacker"));

        [EngineTest("Stun cancels an NPC's queued weapon ability while its basic attacks still land", Category = "Ability", TimeoutSeconds = 60f)]
        public static Task StunCancelsNpcQueuedAbility(EngineTestContext ctx) =>
            AssertNpcQueuedAbilityCancelled(ctx, attacker =>
                ApplyEffectToObject(DurationType.Temporary, EffectStunned(), attacker, 10f));

        [EngineTest("Daze cancels a player's queued weapon ability while their basic attacks still land", Category = "Ability", TimeoutSeconds = 90f)]
        public static async Task DazeCancelsPlayerQueuedAbility(EngineTestContext ctx)
        {
            using var player = await PlayerAbilityFixture.CreateAsync(ctx);
            var attacker = player.Creature;
            player.Update(record =>
            {
                record.Skills[SkillType.Vibroknife].Rank = 50;
                record.Perks[PerkType.PathogenStrike] = 1;
            });
            var (target, main, off) = await PrepareAsync(ctx, attacker);
            await ctx.ExecuteInCreatureContextAsync(attacker, () =>
            {
                CreaturePlugin.AddFeat(attacker, QueuedFeat);
                player.Update(record => record.Stamina = Stat.GetMaxStamina(attacker));
            });
            await ctx.WaitFrameAsync();
            await AssertCancelledAsync(ctx, attacker, target, main, off,
                () => ctx.Assert(StatusEffect.ApplyStatusEffect<DazedStatusEffect>(attacker, attacker, 10f), "Daze lands on the player"));
        }

        [EngineTest("A reserved attack still delivers its queued weapon ability when daze lands before its hit resolves", Category = "Ability", TimeoutSeconds = 60f)]
        public static async Task ReservedAttackDeliversQueuedAbility(EngineTestContext ctx)
        {
            var attacker = await SpawnNpcAttackerAsync(ctx);
            var (target, main, _) = await PrepareAsync(ctx, attacker);
            var restoreImpacts = CountImpacts(attacker);
            var queuedAfterDaze = false;
            var queuedForLaterAttack = true;
            try
            {
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, QueuedFeat, GetLocation(target)), "Pathogen Strike queues");
                    // The landed roll reserved the ability and replaced its weapon damage.
                    UsePerkFeat.ReserveQueuedWeaponAbilityAttack(attacker, 0, main, target);
                    ctx.Assert(StatusEffect.ApplyStatusEffect<DazedStatusEffect>(attacker, attacker, 10f), "Daze lands on the attacker");
                    queuedAfterDaze = UsePerkFeat.HasQueuedWeaponAbility(attacker);
                    // A later attack starting while the reserved hit is pending cannot use the queue.
                    UsePerkFeat.BeginWeaponAttackRoll(attacker);
                    queuedForLaterAttack = UsePerkFeat.HasQueuedWeaponAbility(attacker, SkillType.Vibroknife, 1);
                    UsePerkFeat.ResolveQueuedWeaponAbilityHit(attacker, target, main);
                });
                ctx.Assert(queuedAfterDaze, "The reserved attack keeps its ability when daze lands.");
                ctx.Assert(!queuedForLaterAttack, "No later attack can use the queue while the reserved hit is pending.");
                ctx.AssertEqual(1, _impacts, "The reserved hit runs the ability's payload");
                ctx.Assert(!UsePerkFeat.HasQueuedWeaponAbility(attacker), "The resolved hit leaves nothing queued.");
            }
            finally { restoreImpacts(); ResetObservation(); }
        }

        [EngineTest("After daze, a hit on another target does not deliver the reserved queued weapon ability", Category = "Ability", TimeoutSeconds = 60f)]
        public static async Task OtherTargetHitDoesNotDeliverReservedAbility(EngineTestContext ctx)
        {
            var attacker = await SpawnNpcAttackerAsync(ctx);
            var (target, main, _) = await PrepareAsync(ctx, attacker);
            var other = ctx.SpawnCreature("nw_rat001", 1f, 1f);
            await ctx.WaitFrameAsync();
            var restoreImpacts = CountImpacts(attacker);
            var impactsAfterOtherHit = -1;
            var queuedAfterOtherHit = false;
            try
            {
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.MakeHostile(other);
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, QueuedFeat, GetLocation(target)), "Pathogen Strike queues");
                    UsePerkFeat.ReserveQueuedWeaponAbilityAttack(attacker, 0, main, target);
                    ctx.Assert(StatusEffect.ApplyStatusEffect<DazedStatusEffect>(attacker, attacker, 10f), "Daze lands on the attacker");
                    // Another hit with the same weapon arrives first, on a different target.
                    UsePerkFeat.ResolveQueuedWeaponAbilityHit(attacker, other, main);
                    impactsAfterOtherHit = _impacts;
                    queuedAfterOtherHit = UsePerkFeat.HasQueuedWeaponAbility(attacker);
                    UsePerkFeat.ResolveQueuedWeaponAbilityHit(attacker, target, main);
                });
                ctx.AssertEqual(0, impactsAfterOtherHit, "A hit on another target does not deliver the ability");
                ctx.Assert(queuedAfterOtherHit, "The reservation waits for its own hit.");
                ctx.AssertEqual(1, _impacts, "The reserved target's hit delivers the ability");
                ctx.Assert(!UsePerkFeat.HasQueuedWeaponAbility(attacker), "Nothing is left queued.");
            }
            finally { restoreImpacts(); ResetObservation(); }
        }

        [EngineTest("Daze clears a queued weapon ability whose reserved native hit never arrives", Category = "Ability", TimeoutSeconds = 60f)]
        public static async Task DazeClearsReservedHitThatNeverArrives(EngineTestContext ctx)
        {
            var attacker = await SpawnNpcAttackerAsync(ctx);
            var (target, main, _) = await PrepareAsync(ctx, attacker);
            var restoreImpacts = CountImpacts(attacker);
            try
            {
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, QueuedFeat, GetLocation(target)), "Pathogen Strike queues");
                    // The engine drops the on-hit of a native attack whose target dies before the hit lands.
                    UsePerkFeat.ReserveQueuedWeaponAbilityAttack(attacker, 0, main, target);
                    ctx.Assert(StatusEffect.ApplyStatusEffect<DazedStatusEffect>(attacker, attacker, 10f), "Daze lands on the attacker");
                });
                ctx.Assert(UsePerkFeat.HasQueuedWeaponAbility(attacker), "The reserved hit keeps the ability while it can still arrive");
                // The deadline is the hit's flight time plus three seconds, so it still stands well before that.
                await ctx.DelaySecondsAsync(1.5f);
                ctx.Assert(UsePerkFeat.HasQueuedWeaponAbility(attacker), "The reserved hit keeps the ability until its deadline");
                await ctx.WaitUntilAsync(() => !UsePerkFeat.HasQueuedWeaponAbility(attacker), 8f,
                    "the cancelled queue to clear once its reserved hit can no longer arrive");

                await ctx.ExecuteInCreatureContextAsync(attacker, () => UsePerkFeat.ResolveQueuedWeaponAbilityHit(attacker, target, main));
                ctx.AssertEqual(0, _impacts, "A late hit after the deadline delivers nothing");
            }
            finally { restoreImpacts(); ResetObservation(); }
        }

        [EngineTest("A queued weapon ability whose reserved hit is still pending when the queue expires still delivers", Category = "Ability", TimeoutSeconds = 60f)]
        public static async Task ExpiryWaitsForReservedHit(EngineTestContext ctx)
        {
            var attacker = await SpawnNpcAttackerAsync(ctx);
            var (target, main, _) = await PrepareAsync(ctx, attacker);
            var restoreImpacts = CountImpacts(attacker);
            try
            {
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, QueuedFeat, GetLocation(target)), "Pathogen Strike queues"));
                // The queue expires 30 seconds after it was readied. A hit made just before that is still pending then.
                await ctx.DelaySecondsAsync(29f);
                await ctx.ExecuteInCreatureContextAsync(attacker, () => UsePerkFeat.ReserveQueuedWeaponAbilityAttack(attacker, 0, main, target));
                await ctx.DelaySecondsAsync(1.5f);
                ctx.Assert(UsePerkFeat.HasQueuedWeaponAbility(attacker), "Expiry leaves a queue whose reserved hit is pending");
                await ctx.ExecuteInCreatureContextAsync(attacker, () => UsePerkFeat.ResolveQueuedWeaponAbilityHit(attacker, target, main));
                ctx.AssertEqual(1, _impacts, "The reserved hit delivers the ability");
                ctx.Assert(!UsePerkFeat.HasQueuedWeaponAbility(attacker), "Nothing is left queued.");
            }
            finally { restoreImpacts(); ResetObservation(); }
        }

        [EngineTest("A queued weapon ability whose reserved hit was dropped long before still expires on time", Category = "Ability", TimeoutSeconds = 60f)]
        public static async Task ExpiryClearsDroppedReservation(EngineTestContext ctx)
        {
            var attacker = await SpawnNpcAttackerAsync(ctx);
            var (target, main, _) = await PrepareAsync(ctx, attacker);
            var restoreImpacts = CountImpacts(attacker);
            try
            {
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, QueuedFeat, GetLocation(target)), "Pathogen Strike queues");
                    // The engine drops this hit's on-hit (its target died or left), so it never calls back.
                    UsePerkFeat.ReserveQueuedWeaponAbilityAttack(attacker, 0, main, target);
                });
                await ctx.DelaySecondsAsync(30.5f);
                ctx.Assert(!UsePerkFeat.HasQueuedWeaponAbility(attacker), "The queue expires at 30 seconds");
                await ctx.ExecuteInCreatureContextAsync(attacker, () => UsePerkFeat.ResolveQueuedWeaponAbilityHit(attacker, target, main));
                ctx.AssertEqual(0, _impacts, "A later ordinary hit delivers nothing");
            }
            finally { restoreImpacts(); ResetObservation(); }
        }

        [EngineTest("Daze long after a reserved hit was dropped clears the queue at once", Category = "Ability", TimeoutSeconds = 60f)]
        public static async Task DazeClearsLongDroppedReservation(EngineTestContext ctx)
        {
            var attacker = await SpawnNpcAttackerAsync(ctx);
            var (target, main, _) = await PrepareAsync(ctx, attacker);
            var restoreImpacts = CountImpacts(attacker);
            try
            {
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, QueuedFeat, GetLocation(target)), "Pathogen Strike queues");
                    UsePerkFeat.ReserveQueuedWeaponAbilityAttack(attacker, 0, main, target);
                });
                // Longer than the hit's flight time plus the margin, so it can no longer arrive.
                await ctx.DelaySecondsAsync(5f);
                var queuedAfterDaze = true;
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.Assert(StatusEffect.ApplyStatusEffect<DazedStatusEffect>(attacker, attacker, 10f), "Daze lands on the attacker");
                    queuedAfterDaze = UsePerkFeat.HasQueuedWeaponAbility(attacker);
                    UsePerkFeat.ResolveQueuedWeaponAbilityHit(attacker, target, main);
                });
                ctx.Assert(!queuedAfterDaze, "The daze clears the queue at once");
                ctx.AssertEqual(0, _impacts, "A later ordinary hit on the same target delivers nothing");
            }
            finally { restoreImpacts(); ResetObservation(); }
        }

        [EngineTest("Daze clears a queued weapon ability whose reserved shot is discarded in flight", Category = "Ability", TimeoutSeconds = 60f)]
        public static async Task DazeClearsDiscardedReservedShot(EngineTestContext ctx)
        {
            var attacker = await SpawnNpcAttackerAsync(ctx);
            var (target, main, _) = await PrepareAsync(ctx, attacker);
            var restoreImpacts = CountImpacts(attacker);
            Action arrival = null;
            try
            {
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, QueuedFeat, GetLocation(target)), "Pathogen Strike queues");
                    UsePerkFeat.ReserveQueuedWeaponAbilityAttack(attacker, 0, main, target);
                    arrival = UsePerkFeat.CaptureQueuedWeaponAbilityHit(attacker, target, main);
                    ctx.Assert(arrival != null, "The shot captures the queued ability at launch");
                    ctx.Assert(StatusEffect.ApplyStatusEffect<DazedStatusEffect>(attacker, attacker, 10f), "Daze lands on the attacker");
                    ctx.Assert(UsePerkFeat.HasQueuedWeaponAbility(attacker), "The launched shot keeps its ability while in flight");
                    SetPlotFlag(target, false);
                    ApplyEffectToObject(DurationType.Instant, EffectDeath(), target);
                });
                await ctx.WaitFrameAsync();
                await ctx.ExecuteInCreatureContextAsync(attacker, () => arrival());
                ctx.AssertEqual(0, _impacts, "A discarded shot delivers nothing");
                ctx.Assert(!UsePerkFeat.HasQueuedWeaponAbility(attacker),
                    "Once the reserved shot is discarded, the cancelled queue is cleared for every later hit.");
            }
            finally { restoreImpacts(); ResetObservation(); }
        }

        [EngineTest("A dazed attacker's captured shot keeps its queued weapon ability past the native deadline and delivers it on arrival", Category = "Ability", TimeoutSeconds = 60f)]
        public static async Task CapturedShotOutlastsNativeDeadline(EngineTestContext ctx)
        {
            var attacker = await SpawnNpcAttackerAsync(ctx);
            var (target, main, _) = await PrepareAsync(ctx, attacker);
            var restoreImpacts = CountImpacts(attacker);
            Action arrival = null;
            try
            {
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, QueuedFeat, GetLocation(target)), "Pathogen Strike queues");
                    UsePerkFeat.ReserveQueuedWeaponAbilityAttack(attacker, 0, main, target);
                    arrival = UsePerkFeat.CaptureQueuedWeaponAbilityHit(attacker, target, main);
                    ctx.Assert(arrival != null, "The shot captures the queued ability at launch");
                    ctx.Assert(StatusEffect.ApplyStatusEffect<DazedStatusEffect>(attacker, attacker, 10f), "Daze lands on the attacker");
                });
                // Past the native deadline (flight time plus three seconds): a captured shot reports its own arrival.
                await ctx.DelaySecondsAsync(4f);
                ctx.Assert(UsePerkFeat.HasQueuedWeaponAbility(attacker), "The captured shot keeps its ability past the native deadline");
                await ctx.ExecuteInCreatureContextAsync(attacker, () => arrival());
                ctx.AssertEqual(1, _impacts, "The captured shot delivers the ability once");
                ctx.Assert(!UsePerkFeat.HasQueuedWeaponAbility(attacker), "Nothing is left queued.");
            }
            finally { restoreImpacts(); ResetObservation(); }
        }

        [EngineTest("Daze inside an unrelated ability impact cancels a queued weapon ability at once", Category = "Ability", TimeoutSeconds = 60f)]
        public static async Task DazeInsideUnrelatedImpactCancelsQueue(EngineTestContext ctx)
        {
            var attacker = await SpawnNpcAttackerAsync(ctx);
            var (target, _, _) = await PrepareAsync(ctx, attacker);
            var queuedAfterDaze = true;
            try
            {
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, QueuedFeat, GetLocation(target)), "Pathogen Strike queues");
                    Ability.BeginAbilityImpact(attacker, Ability.GetAbilityDetail(FeatType.Renewal1));
                    try
                    {
                        ctx.Assert(StatusEffect.ApplyStatusEffect<DazedStatusEffect>(attacker, attacker, 10f), "Daze lands on the attacker");
                        queuedAfterDaze = UsePerkFeat.HasQueuedWeaponAbility(attacker);
                    }
                    finally { Ability.AbortAbilityImpact(attacker); }
                });
                ctx.Assert(!queuedAfterDaze, "An unrelated impact does not delay the cancellation.");
            }
            finally { ResetObservation(); }
        }

        [EngineTest("A different queued weapon ability replacing a daze-cancelled reserved queue completes the old cost and survives", Category = "Ability", TimeoutSeconds = 60f)]
        public static async Task ReplacementQueueCompletesOldCost(EngineTestContext ctx)
        {
            var attacker = await SpawnNpcAttackerAsync(ctx);
            var (target, main, _) = await PrepareAsync(ctx, attacker);
            var restoreImpacts = CountImpacts(attacker);
            Action oldArrival = null;
            var oldCostOpenBefore = false;
            var oldCostOpenAfter = true;
            try
            {
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.SetNPCPerkLevel(attacker, PerkType.VeiledStrike, 1);
                    CreaturePlugin.AddFeat(attacker, FeatType.VeiledStrike1);
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, QueuedFeat, GetLocation(target)), "Pathogen Strike queues");
                    UsePerkFeat.ReserveQueuedWeaponAbilityAttack(attacker, 0, main, target);
                    oldArrival = UsePerkFeat.CaptureQueuedWeaponAbilityHit(attacker, target, main);
                    ctx.Assert(StatusEffect.ApplyStatusEffect<DazedStatusEffect>(attacker, attacker, 10f), "Daze lands on the attacker");
                    StatusEffect.RemoveStatusEffect<DazedStatusEffect>(attacker);
                    oldCostOpenBefore = HasStaminaCostContext(attacker, QueuedFeat);
                    // Otherwise the second hostile ability is held for the hostile ability delay, not queued.
                    HostileAbilityDelay.EndForTesting(attacker);
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, FeatType.VeiledStrike1, GetLocation(target)),
                        $"Veiled Strike replaces the queue once the daze is gone: {Ability.GetLastActivationDenialReason()}");
                    oldCostOpenAfter = HasStaminaCostContext(attacker, QueuedFeat);
                });
                ctx.Assert(oldCostOpenBefore, "The first queue's paid stamina context is open before it is replaced");
                ctx.Assert(!oldCostOpenAfter, "Replacing the queue completes the old ability's paid stamina context.");

                await ctx.ExecuteInCreatureContextAsync(attacker, () => oldArrival());
                ctx.AssertEqual(0, _impacts, "The old shot cannot deliver the replaced ability");
                await ctx.WaitFrameAsync();
                ctx.Assert(UsePerkFeat.TryGetQueuedWeaponAbility(attacker, out var queued) && queued.Name.StartsWith("Veiled Strike"),
                    "The replacement queue survives the old queue's cancellation.");
            }
            finally
            {
                restoreImpacts();
                UsePerkFeat.ClearQueuedAbility(attacker);
                ResetObservation();
            }
        }

        private static bool HasStaminaCostContext(uint creature, FeatType feat)
        {
            var costs = (System.Collections.IDictionary)typeof(Combat)
                .GetField("_abilityStaminaCosts", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
            return costs.Contains((creature, Ability.GetAbilityDetail(feat)));
        }

        /// <summary>Counts how often Pathogen Strike's real payload runs for the activator; returns the restore.</summary>
        private static Action CountImpacts(uint activator)
        {
            var ability = Ability.GetAbilityDetail(QueuedFeat);
            var original = ability.ImpactAction;
            _impacts = 0;
            ability.ImpactAction = (source, target, level, location) =>
            {
                if (source == activator)
                    _impacts++;
                original?.Invoke(source, target, level, location);
            };
            return () => ability.ImpactAction = original;
        }

        private static async Task AssertNpcQueuedAbilityCancelled(EngineTestContext ctx, Action<uint> incapacitate)
        {
            var attacker = await SpawnNpcAttackerAsync(ctx);
            var (target, main, off) = await PrepareAsync(ctx, attacker);
            await AssertCancelledAsync(ctx, attacker, target, main, off, () => incapacitate(attacker));
        }

        private static async Task AssertCancelledAsync(EngineTestContext ctx, uint attacker, uint target, uint main, uint off,
            Action incapacitate)
        {
            try
            {
                var staminaAfterQueue = 0;
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, QueuedFeat, GetLocation(target)), "Pathogen Strike queues");
                    ctx.Assert(UsePerkFeat.HasQueuedWeaponAbility(attacker), "Pathogen Strike waits for a landed hit");
                    staminaAfterQueue = Stat.GetCurrentStamina(attacker);
                    incapacitate();
                });
                await ctx.WaitFrameAsync();
                ctx.Assert(Ability.IsIncapacitated(attacker), "The attacker is incapacitated");
                ctx.Assert(!UsePerkFeat.HasQueuedWeaponAbility(attacker), "Incapacitation cancels the queued weapon ability.");
                ctx.AssertEqual(staminaAfterQueue, Stat.GetCurrentStamina(attacker), "The cancelled ability's stamina stays spent");
                var (onRecast, _) = Recast.IsOnRecastDelay(attacker, RecastGroup.PathogenStrike);
                ctx.Assert(onRecast, "The cancelled ability's recast stays spent.");

                _hits.Clear();
                _observedAttacker = attacker;
                Combat.SetAutoAttackHitResolutionOverride(true);
                await ctx.ExecuteInCreatureContextAsync(attacker, () => ResolveCycle(attacker, target));
                await ctx.DelaySecondsAsync(0.5f);
                ctx.AssertEqual(1, _hits.Count(hit => hit.Weapon == main),
                    "The main-hand basic attack lands instead of being replaced by the cancelled ability");
                ctx.AssertEqual(1, _hits.Count(hit => hit.Weapon == off), "The off-hand basic attack lands");
            }
            finally { ResetObservation(); }
        }

        private static async Task<uint> SpawnNpcAttackerAsync(EngineTestContext ctx)
        {
            var attacker = ctx.SpawnCreature("nw_bandit001", -0.5f);
            await ctx.WaitFrameAsync();
            await ctx.ExecuteInCreatureContextAsync(attacker, () =>
            {
                ctx.SetNPCResources(attacker, 100, 100);
                ctx.SetNPCPerkLevel(attacker, PerkType.PathogenStrike, 1);
                CreaturePlugin.AddFeat(attacker, QueuedFeat);
            });
            return attacker;
        }

        private static async Task<(uint Target, uint Main, uint Off)> PrepareAsync(EngineTestContext ctx, uint attacker)
        {
            var target = ctx.SpawnCreature("nw_rat001", 1f);
            await ctx.WaitFrameAsync();
            var main = await ctx.EquipItemAsync(attacker, "nw_wswss001", InventorySlot.RightHand);
            var off = await ctx.EquipItemAsync(attacker, "nw_wswss001", InventorySlot.LeftHand);
            await ctx.ExecuteInCreatureContextAsync(attacker, () =>
            {
                AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.DMG, -1, 20), main);
                AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.DMG, -1, 20), off);
                SetEventScript(attacker, EventScript.Creature_OnHeartbeat, "");
                SetEventScript(attacker, EventScript.Creature_OnNotice, "");
                SetEventScript(target, EventScript.Creature_OnHeartbeat, "");
                SetEventScript(target, EventScript.Creature_OnNotice, "");
                SetEventScript(target, EventScript.Creature_OnMeleeAttacked, "");
                ctx.SuppressNPCNaturalRegen(target);
                Stat.SetNPCMaxHitPoints(target, 20000, true);
                ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), target, 90f);
                TemporaryStatModifier.Add(target, StatType.MeleeDeflection, -100, 90f);
                ctx.MakeHostile(target);
            });
            return (target, main, off);
        }

        private static void ResolveCycle(uint attacker, uint target)
        {
            var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker).AsNWSCreature();
            var round = native.m_pcCombatRound;
            round.StartCombatRound(target);
            var count = WeaponAttackCycle.PrepareDualWieldAttacks(round, 2);
            StatusEffect.BeginNativeAttackSwing(attacker);
            try { native.ResolveAttack(target, count, Combat.BaseAttackDelayMilliseconds); }
            finally { StatusEffect.EndNativeAttackSwing(attacker); }
        }

        private static void ResetObservation()
        {
            Combat.SetAutoAttackHitResolutionOverride(null);
            _observedAttacker = OBJECT_INVALID;
            _hits.Clear();
        }
    }
}
