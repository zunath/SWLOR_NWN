using System;
using System.Collections.Generic;
using System.Linq;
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

        [EngineTest("A landed swing still delivers its queued weapon ability when daze lands before its hit resolves", Category = "Ability", TimeoutSeconds = 60f)]
        public static async Task LandedSwingDeliversQueuedAbility(EngineTestContext ctx)
        {
            var attacker = await SpawnNpcAttackerAsync(ctx);
            var (target, main, _) = await PrepareAsync(ctx, attacker);
            try
            {
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, QueuedFeat, GetLocation(target)), "Pathogen Strike queues");
                    // The landed roll reserved the ability and replaced its weapon damage.
                    UsePerkFeat.ReserveQueuedWeaponAbilityAttack(attacker, 0, main);
                    ctx.Assert(StatusEffect.ApplyStatusEffect<DazedStatusEffect>(attacker, attacker, 10f), "Daze lands on the attacker");
                });
                await ctx.WaitFrameAsync();
                ctx.Assert(UsePerkFeat.HasQueuedWeaponAbility(attacker),
                    "The landed swing keeps its ability until its hit resolves.");

                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                    UsePerkFeat.ResolveQueuedWeaponAbilityHit(attacker, target, main));
                ctx.Assert(!UsePerkFeat.HasQueuedWeaponAbility(attacker), "The resolved hit consumes the queued ability.");

                // The deferred cancellation must not touch anything once the hit has consumed the queue.
                await ctx.DelaySecondsAsync(1f);
                ctx.Assert(!UsePerkFeat.HasQueuedWeaponAbility(attacker), "Nothing is left queued after the deferred check.");
            }
            finally { ResetObservation(); }
        }

        [EngineTest("Daze clears a queued weapon ability whose landed swing never resolves", Category = "Ability", TimeoutSeconds = 60f)]
        public static async Task DazeClearsUnresolvedReservation(EngineTestContext ctx)
        {
            var attacker = await SpawnNpcAttackerAsync(ctx);
            var (target, main, _) = await PrepareAsync(ctx, attacker);
            try
            {
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, QueuedFeat, GetLocation(target)), "Pathogen Strike queues");
                    UsePerkFeat.ReserveQueuedWeaponAbilityAttack(attacker, 0, main);
                    ctx.Assert(StatusEffect.ApplyStatusEffect<DazedStatusEffect>(attacker, attacker, 10f), "Daze lands on the attacker");
                });

                await ctx.WaitUntilAsync(() => !UsePerkFeat.HasQueuedWeaponAbility(attacker), 5f,
                    "daze to clear a reservation whose hit never arrives");

                // A late hit for the cleared reservation applies nothing and leaves no state behind.
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                    UsePerkFeat.ResolveQueuedWeaponAbilityHit(attacker, target, main));
                ctx.Assert(!UsePerkFeat.HasQueuedWeaponAbility(attacker), "A late hit does not restore the queue.");
            }
            finally { ResetObservation(); }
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
