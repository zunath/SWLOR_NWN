using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using NWN.Native.API;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using DurationType = SWLOR.NWN.API.NWScript.Enum.DurationType;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using EquipmentSlot = NWN.Native.API.EquipmentSlot;
using AbilityType = SWLOR.NWN.API.NWScript.Enum.AbilityType;
using ObjectType = SWLOR.NWN.API.NWScript.Enum.ObjectType;
using BaseItem = SWLOR.NWN.API.NWScript.Enum.Item.BaseItem;
using SWLOR.Game.Server.Feature.GuiDefinition.CharacterSheetWindow;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class DualWieldEngineTests
    {
        private static uint _observedAttacker = OBJECT_INVALID;
        private static readonly List<(uint Weapon, CombatDamageType Type, DateTime Time)> _hits = new();
        private static readonly List<uint> _itemHits = new();

        [EngineTest("Twinblade commanded attacks use both ends with Dual Wield delay reduction", Category = "DoubleWeapon", TimeoutSeconds = 30f)]
        public static Task TwinbladeAttackCadence(EngineTestContext ctx) => AssertDoubleWeaponAttackCadence(ctx, "b_twinblade");

        [EngineTest("Saberstaff commanded attacks use both ends with Dual Wield delay reduction", Category = "DoubleWeapon", TimeoutSeconds = 30f)]
        public static Task SaberstaffAttackCadence(EngineTestContext ctx) => AssertDoubleWeaponAttackCadence(ctx, "trn_saberstaff_1");

        private static async Task AssertDoubleWeaponAttackCadence(EngineTestContext ctx, string resref)
        {
            var attacker = ctx.SpawnCreature("nw_bandit001", -0.5f);
            var target = ctx.SpawnCreature("nw_rat001", 1f);
            await ctx.WaitFrameAsync();
            var weapon = await ctx.EquipItemAsync(attacker, resref, InventorySlot.RightHand);
            var rawDelay = 0;
            var effectiveDelay = 0;
            try
            {
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ConfigureWeapon(weapon, CombatDamageType.Ice);
                    ctx.SuppressNPCNaturalRegen(target);
                    CreatureStat.SetNPCMaxHitPoints(target, 20000, true);
                    ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), target, 60f);
                    TemporaryStatModifier.Add(target, StatType.MeleeDeflection, -100, 60f);
                    ctx.MakeHostile(target);
                    ctx.Assert(!GetIsObjectValid(GetItemInSlot(InventorySlot.LeftHand, attacker)), "A double weapon has no separately equipped left-hand weapon");
                    ctx.Assert(EquipmentPredicates.HasDualWield(attacker), "Double weapons are eligible for Dual Wield");
                    ctx.AssertEqual(weapon, EquipmentPredicates.GetOffhandAttackWeapon(attacker), "The second striking end is the same equipped item");
                    var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker).AsNWSCreature();
                    ctx.AssertEqual(weapon, native.m_pcCombatRound.GetCurrentAttackWeapon(2)?.m_idSelf ?? OBJECT_INVALID,
                        "The native off-hand roll selects the double weapon, not unarmed damage");
                    var delayUnits = 0;
                    for (var ip = GetFirstItemProperty(weapon); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(weapon))
                        if (GetItemPropertyType(ip) == ItemPropertyType.Delay)
                            delayUnits += GetItemPropertyCostTableValue(ip) * 10;
                    rawDelay = GameServices.CombatAttackTiming.CalculateAttackDelay(attacker);
                    ctx.AssertEqual(CombatRules.CalculateAttackDelayMilliseconds(delayUnits, delayUnits, 0, 0), rawDelay,
                        "Both ends pay the same paired-weapon delay budget as two separate weapons");
                    ctx.SetNPCPerkLevel(attacker, PerkType.DualWield, 3);
                    ctx.AssertEqual(30, GameServices.CombatAttackTiming.CalculateOffhandAttackDelayReduction(attacker), "Dual Wield III applies to the second end");
                    var masteredDelay = GameServices.CombatAttackTiming.CalculateAttackDelay(attacker);
                    ctx.Assert(masteredDelay < rawDelay, "Dual Wield III improves the shared cycle cadence");
                    ctx.AssertEqual(CombatRules.CalculateAttackDelayMilliseconds(delayUnits, delayUnits, 0, 30), masteredDelay,
                        "The perk reduces only the second end's delay");
                    rawDelay = masteredDelay;
                    effectiveDelay = CombatRules.CalculateEffectiveAttackDelay(rawDelay);
                    ctx.Assert(effectiveDelay > CombatRules.BaseAttackDelayMilliseconds, "The ordinary fixture does not batch hasted rolls");
                });
                await ctx.WaitFrameAsync();
                _observedAttacker = attacker;
                _hits.Clear();
                GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(true);
                AssignCommand(attacker, () => ActionAttack(target));
                await ctx.WaitUntilAsync(() => _hits.Count > 0, 5f, "the first double-weapon attack");
                var firstHit = _hits[0].Time;
                await ctx.WaitUntilAsync(() => _hits.Count >= 2, 3f, "the second striking end");
                ctx.AssertEqual(weapon, _hits[0].Weapon, "The first end uses the equipped double weapon");
                ctx.AssertEqual(weapon, _hits[1].Weapon, "The second end uses that item's full weapon profile");
                ctx.Assert((_hits[1].Time - firstHit).TotalMilliseconds >= 1000,
                    $"The second real damage roll waits for the first swing and its ready transition (observed {(_hits[1].Time - firstHit).TotalMilliseconds:0}ms, cycle {effectiveDelay}ms)");
                await ctx.DelaySecondsAsync(Math.Max(0f, effectiveDelay / 1000f - 1.5f));
                ctx.AssertEqual(2, _hits.Count, "Only the two budgeted rolls occur inside the first ordinary delay cycle");
                await ctx.WaitUntilAsync(() => _hits.Count >= 3, 5f, "the next double-weapon cycle");
                var gap = (_hits[2].Time - firstHit).TotalMilliseconds;
                ctx.Assert(gap >= effectiveDelay - 100, "The next cycle waits for the paired delay gate");
                ctx.Log($"{resref}: two rolls per cycle; raw delay {rawDelay}ms, effective delay {effectiveDelay}ms, observed cycle gap {gap:0}ms.");
            }
            finally
            {
                AssignCommand(attacker, () => ClearAllActions());
                CombatOffHandCycle.CancelPendingHand(attacker);
                ResetObservation();
            }
        }

        [EngineTest("Dual wield commanded animation sequence delivers main then off before the next cycle", Category = "DualWield", TimeoutSeconds = 60f)]
        public static Task CommandedAnimationSequence(EngineTestContext ctx) => AssertCommandedAnimationSequence(ctx, 23);

        [EngineTest("Dual wield fastest commanded animation sequence retains both visible hands", Category = "DualWield", TimeoutSeconds = 60f)]
        public static Task FastCommandedAnimationSequence(EngineTestContext ctx) => AssertCommandedAnimationSequence(ctx, 0);

        private static async Task AssertCommandedAnimationSequence(EngineTestContext ctx, int delay)
        {
            var (attacker, target, main, off) = await CreatePair(ctx);
            try
            {
                GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(true);
                _observedAttacker = attacker;
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    if (delay > 0)
                    {
                        AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.Delay, -1, delay), main);
                        AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.Delay, -1, delay), off);
                    }
                });
                _hits.Clear();
                var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker).AsNWSCreature();
                var packets = new List<(ushort Animation, byte Hand, ushort Duration, long Time)>();
                var damageTimes = new List<long>();
                var previousHp = GetCurrentHitPoints(target);
                var started = Environment.TickCount64;
                var previous = "";
                AssignCommand(attacker, () => ActionAttack(target));
                while (Environment.TickCount64 - started < 5000)
                {
                    var hp = GetCurrentHitPoints(target);
                    if (hp < previousHp) damageTimes.Add(Environment.TickCount64);
                    previousHp = hp;
                    var action = native.m_lQueuedActions.IsEmpty() != 0 ? uint.MaxValue : native.m_lQueuedActions.GetHead().m_nActionId;
                    var state = $"pose={native.m_nAnimation} queuedAction={action} attack={native.m_pcCombatRound.m_nCurrentAttack} paused={native.m_pcCombatRound.m_bRoundPaused}";
                    var nativeChanged = state != previous;
                    if (nativeChanged) { ctx.Log($"{Environment.TickCount64 - started}ms {state}"); previous = state; }
                    // Include native pose changes, not just our forced updates: the engine
                    // returning to ready must not cancel/restart the current visible hand.
                    if (CombatSwingAnimation.NeedsAnimationUpdate(native, 0xfffffffe) || nativeChanged && packets.Count > 0)
                    {
                        var packet = ReadAnimationPacket(native);
                        if ((packet.Updates & 4) != 0)
                            packets.Add((packet.Animation, packet.Weapon, packet.Duration, Environment.TickCount64));
                        ctx.Log($"{Environment.TickCount64 - started}ms packet pose={packet.Animation} hand={packet.Weapon} length={packet.Duration}");
                    }
                    if (packets.Count >= 4) break;
                    await ctx.WaitFrameAsync();
                }
                var swings = packets.Where(p => p.Animation == 9).ToArray();
                ctx.AssertEqual(2, swings.Length, "A real attack action delivers both visible hands in the first cycle");
                ctx.AssertEqual((byte)1, swings[0].Hand, "Main hand plays first");
                ctx.AssertEqual((byte)2, swings[1].Hand, "Off hand follows");
                var expectedLength = (ushort)(delay > 0 ? 1000 : 775);
                ctx.AssertEqual(expectedLength, swings[0].Duration, "Main hand uses the clip length, shortened only at the fastest cadence");
                ctx.AssertEqual(expectedLength, swings[1].Duration, "Off hand gets the same complete animation slot");
                ctx.Assert(packets.Select(p => p.Animation).SequenceEqual(new ushort[] { 9, 1, 9, 1 }),
                    "Each hand has a distinct attack-to-ready transition on the wire");
                ctx.Assert(swings[1].Time - swings[0].Time >= swings[0].Duration + WeaponAttackAnimation.TransitionDuration,
                    "The first swing and its transition finish before the second begins");
                ctx.Assert(packets[^1].Time - swings[1].Time >= swings[1].Duration, "The off-hand animation finishes before returning to ready");
                ctx.AssertEqual(2, _hits.Count, "Presentation does not add gameplay attacks");
                ctx.Assert((_hits[1].Time - _hits[0].Time).TotalMilliseconds >= expectedLength + WeaponAttackAnimation.TransitionDuration - 50,
                    "Off-hand hit calculation and on-hit effects wait for the second swing");
                ctx.AssertEqual(2, damageTimes.Count, "Target HP falls separately for each hand");
                ctx.Assert(damageTimes[1] - damageTimes[0] >= expectedLength + WeaponAttackAnimation.TransitionDuration - 100,
                    "Actual native damage is staggered with the swings, not only its feedback");
            }
            finally
            {
                AssignCommand(attacker, () => ClearAllActions());
                ResetObservation();
            }
        }

        [EngineTest("Dual wield interrupted sequence cancels the pending off hand", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task InterruptedOffHand(EngineTestContext ctx)
        {
            foreach (var interruption in new[] { "stop", "weapon", "target death", "attacker death", "range", "target change", "paralysis" })
            {
                var (attacker, target, main, off) = await CreatePair(ctx);
                try
                {
                    _observedAttacker = attacker;
                    _hits.Clear();
                    GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(true);
                    AssignCommand(attacker, () => ActionAttack(target));
                    await ctx.WaitUntilAsync(() => _hits.Count > 0, 5f, "the main-hand roll");
                    ctx.AssertEqual(1, _hits.Count, "The off hand has not resolved with the main hand");
                    await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                    {
                        switch (interruption)
                        {
                            case "stop": ClearAllActions(); break;
                            case "weapon": DestroyObject(off); break;
                            case "target death": ApplyEffectToObject(DurationType.Instant, EffectDeath(), target); break;
                            case "attacker death": ApplyEffectToObject(DurationType.Instant, EffectDeath(), attacker); break;
                            case "target change":
                                ClearAllActions();
                                ActionAttack(ctx.SpawnCreature("nw_rat001", 1f));
                                break;
                            case "paralysis": ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), attacker, 5f); break;
                            case "range":
                                var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(target).AsNWSCreature();
                                var position = native.m_vPosition;
                                native.m_vPosition = new Vector(position.x + 30, position.y, position.z);
                                break;
                        }
                    });
                    await ctx.DelaySecondsAsync(1.3f);
                    ctx.AssertEqual(0, _hits.Count(hit => hit.Weapon == off), $"No delayed off-hand hit after {interruption}");
                    ctx.Log($"Pending off hand cancelled after {interruption}");
                }
                finally
                {
                    if (GetIsObjectValid(attacker)) AssignCommand(attacker, () => ClearAllActions());
                    CombatOffHandCycle.CancelPendingHand(attacker);
                    ResetObservation();
                }
            }
        }

        [EngineTest("Dual wield staggered hits consume a queued ability once and retain the other hand", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task StaggeredQueuedAbility(EngineTestContext ctx)
        {
            var (attacker, target, main, off) = await CreatePair(ctx);
            try
            {
                _observedAttacker = attacker;
                _hits.Clear();
                _itemHits.Clear();
                GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(true);
                ctx.ApplyStandardOnHitProperty(main);
                ctx.ApplyStandardOnHitProperty(off);
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    foreach (var weapon in new[] { main, off })
                        AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.Delay, -1, 23), weapon);
                    ctx.SetNPCResources(attacker, 100, 100);
                    ctx.SetNPCPerkLevel(attacker, PerkType.PathogenStrike, 1);
                    CreaturePlugin.AddFeat(attacker, FeatType.PathogenStrike1);
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, FeatType.PathogenStrike1, GetLocation(target)), "Pathogen Strike queues");
                    ActionAttack(target);
                });
                await ctx.WaitUntilAsync(() => _itemHits.Contains(off), 5f, "the delayed off-hand item hit");
                ctx.Assert(!CombatQueuedWeaponAbility.HasQueuedWeaponAbility(attacker), "The main-hand item hit consumed the queued ability");
                ctx.AssertEqual(1, _itemHits.Count(weapon => weapon == main), "The main hand delivers one item hit");
                ctx.AssertEqual(1, _itemHits.Count(weapon => weapon == off), "The off hand delivers one later item hit");
                ctx.AssertEqual(1, _hits.Count(hit => hit.Weapon == off && hit.Type == CombatDamageType.Poison),
                    "The delayed off hand retains its ordinary poison damage");
            }
            finally
            {
                AssignCommand(attacker, () => ClearAllActions());
                CombatOffHandCycle.CancelPendingHand(attacker);
                ResetObservation();
            }
        }

        [EngineTest("Dual wield explicit swing variants preserve equipment and queued ability mappings", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task ExplicitSwingVariants(EngineTestContext ctx)
        {
            var (attacker, target, _, _) = await CreatePair(ctx);
            await ctx.ExecuteInCreatureContextAsync(attacker, () =>
            {
                var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker).AsNWSCreature();
                ReplaceObjectAnimation(attacker, "1hslashl", "nwslashl");
                ReplaceObjectAnimation(attacker, "2hslashl", "ca_attack");
                var saved = WeaponAttackAnimation.ReadAnimationReplacements(native);
                foreach (var variant in Enumerable.Range(0, 3))
                {
                    var suffix = new[] { "slashl", "slashr", "stab" }[variant];
                    try
                    {
                        WeaponAttackAnimation.WithSwingVariant(native, variant, () =>
                        {
                            var projected = WeaponAttackAnimation.ReadAnimationReplacements(native);
                            ctx.AssertEqual("2w" + suffix, projected["2wslashl"], "The client's repeated main-hand clip is explicitly replaced");
                            ctx.AssertEqual("nw" + suffix, projected["1hslashl"], "Katar keeps its unarmed family");
                            ctx.AssertEqual("ca_attack", projected["2hslashl"], "Queued ability clip is preserved");
                            ctx.Assert(!projected.ContainsKey("2wslasho"), "The off-hand clip remains distinct");
                            throw new InvalidOperationException("test mapping failure");
                        });
                    }
                    catch (InvalidOperationException ex) when (ex.Message == "test mapping failure") { }
                    var restored = WeaponAttackAnimation.ReadAnimationReplacements(native);
                    ctx.AssertEqual(saved.Count, restored.Count, "Temporary variant keys are removed even on failure");
                    ctx.Assert(saved.All(pair => restored.GetValueOrDefault(pair.Key) == pair.Value), "All original mappings are restored");
                }
                var first = ResolveCycle(attacker, target, 2);
                native.SetAnimation(9);
                CombatSwingAnimation.Capture(native, first, 5900);
                ctx.AssertEqual((ushort)1000, ReadAnimationPacket(native).Duration, "The opening hand has a full animation duration");
            });
            // Deliberately miss the nominal frame boundary. A late observer still receives
            // a complete off-hand animation, never a shortened catch-up burst.
            var deadline = DateTime.UtcNow.AddMilliseconds(1200);
            await ctx.WaitUntilAsync(() => DateTime.UtcNow >= deadline, 4f, "the full main-hand animation");
            await ctx.ExecuteInCreatureContextAsync(attacker, () =>
            {
                var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker).AsNWSCreature();
                ctx.AssertEqual((ushort)1, ReadAnimationPacket(native).Animation, "Late updates still send the ready transition first");
            });
            await ctx.DelaySecondsAsync(0.15f);
            await ctx.ExecuteInCreatureContextAsync(attacker, () =>
            {
                var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker).AsNWSCreature();
                var packet = ReadAnimationPacket(native);
                ctx.AssertEqual((byte)2, packet.Weapon, "Off hand follows the completed main hand");
                ctx.AssertEqual((ushort)1000, packet.Duration, "Late updates never accelerate the off hand");
            });
        }

        [EngineTest("Dual wield legacy basic vibroblade repair restores matching noncritical damage", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task BasicVibrobladeDamage(EngineTestContext ctx)
        {
            var attacker = ctx.SpawnCreature("nw_bandit001", -0.5f);
            var target = ctx.SpawnCreature("nw_rat001", 1f);
            await ctx.WaitFrameAsync();
            var main = await ctx.EquipItemAsync(attacker, "b_longsword", InventorySlot.RightHand);
            var off = await ctx.EquipItemAsync(attacker, "b_longsword", InventorySlot.LeftHand);
            var nativeMain = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(main).AsNWSItem();
            await ctx.ExecuteInCreatureContextAsync(attacker, () =>
            {
                using var legacyResref = new CExoString("longsword_b");
                nativeMain.m_sTemplate = legacyResref;
                SetName(main, BasicVibrobladeCompatibility.DisplayName);
                foreach (var property in Properties(main).Where(ip => GetItemPropertyType(ip) == ItemPropertyType.DMG ||
                                                                      GetItemPropertyType(ip) == ItemPropertyType.RequiresSkill))
                    RemoveItemProperty(main, property);
                SetLocalString(main, "_TEST_PRESERVED", "kept");
            });
            await ctx.WaitUntilAsync(() => !Properties(main).Any(ip => GetItemPropertyType(ip) == ItemPropertyType.DMG), 3f, "legacy missing-DMG fixture");
            await ctx.ExecuteInCreatureContextAsync(attacker, () =>
            {
                ctx.AssertEqual("longsword_b", GetResRef(main), "Fixture uses the retired template from the saved character");
                ctx.Assert(BasicVibrobladeCompatibility.Normalize(main), "Repair finds the equipped legacy item");
                ctx.Assert(!BasicVibrobladeCompatibility.Normalize(off), "The current template needs no repair");
                ctx.Assert(!BasicVibrobladeCompatibility.Normalize(main), "Repair is idempotent");
                foreach (var item in new[] { main, off })
                {
                    var dmg = Properties(item).Where(ip => GetItemPropertyType(ip) == ItemPropertyType.DMG).ToArray();
                    ctx.AssertEqual(1, dmg.Length, "Exactly one DMG property survives repair");
                    ctx.AssertEqual(5, GetItemPropertyCostTableValue(dmg[0]), "Both basic vibroblades use canonical DMG 5");
                    ctx.AssertEqual(BasicVibrobladeCompatibility.DisplayName, GetName(item), "Basic vibroblade name is retained");
                }
                ctx.AssertEqual("kept", GetLocalString(main, "_TEST_PRESERVED"), "Existing item data is retained");
                SetName(main, "My custom blade");
                BasicVibrobladeCompatibility.Normalize(main);
                ctx.AssertEqual("My custom blade", GetName(main), "Custom names are not replaced");
                var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker).AsNWSCreature();
                var defender = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(target).AsNWSObject();
                native.m_pcCombatRound.StartCombatRound(target);
                CombatOffHandCycleService.PrepareDualWieldAttacks(native.m_pcCombatRound, 2);
                var damage = new[] { new List<int>(), new List<int>() };
                for (var hand = 0; hand < 2; hand++)
                for (var sample = 0; sample < 128; sample++)
                {
                    native.m_pcCombatRound.m_nCurrentAttack = (byte)hand;
                    // Explicitly noncritical; bypass random attack outcomes to compare the
                    // same real damage hook for each equipped weapon.
                    damage[hand].Add(native.m_pStats.GetDamageRoll(defender, hand, 0, 0, 0, 0));
                }
                ctx.Assert(Math.Abs(damage[0].Average() - damage[1].Average()) < 2,
                    $"Identical noncritical weapon profiles agree: main {damage[0].Min()}-{damage[0].Max()}, off {damage[1].Min()}-{damage[1].Max()}");
            });
        }

        private static SWLOR.NWN.API.Engine.ItemProperty[] Properties(uint item)
        {
            var result = new List<SWLOR.NWN.API.Engine.ItemProperty>();
            for (var property = GetFirstItemProperty(item); GetIsItemPropertyValid(property); property = GetNextItemProperty(item))
                result.Add(property);
            return result.ToArray();
        }

        [EngineTest("Dual wield fresh animation bursts bypass an unchanged native attack pose", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task FreshAnimationBursts(EngineTestContext ctx)
        {
            var (attacker, target, _, _) = await CreatePair(ctx);
            await ctx.ExecuteInCreatureContextAsync(attacker, () =>
            {
                var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker).AsNWSCreature();
                var first = ResolveCycle(attacker, target, 2);
                native.SetAnimation(9);
                // The engine's complete update-difference pass requires a logged-in
                // network client. Exercise our refresh predicate and the real packet
                // writer here, without invoking unrelated native client/session checks.
                CombatSwingAnimation.Capture(native, first, 5900);
                ctx.Assert(CombatSwingAnimation.NeedsAnimationUpdate(native, 0xfffffffe),
                    "An unchanged attack pose still gets a fresh burst");
                var packet = ReadAnimationPacket(native);
                ctx.AssertEqual((byte)1, packet.Count, "The real write hook serializes one visual swing");
                ctx.AssertEqual((byte)1, packet.Weapon, "The first fresh burst shows the main hand");
                ctx.Assert((packet.Updates & 0x1000000) != 0, "Swing replacements accompany the attack packet");
                ctx.AssertEqual(0u, ReadAnimationPacket(native, 0).Updates,
                    "Unrelated updates do not prematurely reset the current swing's replacements");
                ctx.Assert(!CombatSwingAnimation.NeedsAnimationUpdate(native, 0xfffffffe),
                    "A frame already sent is not restarted on every network tick");
                ctx.Assert(CombatSwingAnimation.NeedsAnimationUpdate(native, 0xfffffffd),
                    "Another observer still receives its own first frame");
                CombatSwingAnimation.Capture(native, first, 5900);
                ctx.Assert(CombatSwingAnimation.NeedsAnimationUpdate(native, 0xfffffffe),
                    "The next cycle sends a fresh burst even with the same target and pose");
                native.SetAnimation(1);
                // SetAnimation may translate Ready to Pause for this NPC's ambient state.
                ctx.Assert(native.m_nAnimation != 9, "The native action left its attack pose");
                ctx.Assert(!CombatSwingAnimation.NeedsAnimationUpdate(native, 0xfffffffe),
                    "Interrupted playback does not request another attack update");
                var interrupted = ReadAnimationPacket(native);
                ctx.AssertEqual((ushort)native.m_nAnimation, interrupted.Animation,
                    "An interrupted attack is not forced back into combat playback");
                ctx.Assert((interrupted.Updates & 0x1000000) != 0, "Interruption restores the real replacement list on the client");
                ctx.AssertEqual(4u, ReadAnimationPacket(native).Updates, "Restoration is sent only once");
            });
        }

        [EngineTest("Dual wield animation packets retain each hand and restore native combat data", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task AnimationPacketsPreserveCombat(EngineTestContext ctx)
        {
            var (attacker, target, _, _) = await CreatePair(ctx);
            try
            {
                GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(true);
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker).AsNWSCreature();
                    foreach (var count in new[] { 2, 5, 6 })
                    {
                        var first = ResolveCycle(attacker, target, count);
                        var round = native.m_pcCombatRound;
                        var end = round.m_nCurrentAttack;
                        var saved = Enumerable.Range(first, count).Select(i => WeaponAttackAnimation.Roll.Read(round.GetAttack(i))).ToArray();
                        var animation = native.m_nAnimation;
                        var onHand = round.m_nOnHandAttacks;
                        var offHand = round.m_nOffHandAttacks;
                        var ordered = WeaponAttackAnimation.OrderForPlayback(saved);
                        foreach (var roll in ordered)
                        {
                            var duration = WeaponAttackAnimation.SwingDuration;
                            WeaponAttackAnimation.WithProjectedAttack(native, roll, duration, () =>
                            {
                                var packet = ReadAnimationPacket(native);
                                ctx.AssertEqual((ushort)9, packet.Animation, "Packet uses the native attack animation");
                                ctx.AssertEqual((byte)1, packet.Count, "One animation per packet bypasses the native three-attack limit");
                                ctx.AssertEqual(roll.Weapon, packet.Weapon, "Packet retains the intended hand even in a six-roll batch");
                                ctx.AssertEqual((ushort)duration, packet.Duration, "Packet carries the exclusive animation slot");
                            });
                        }
                        try
                        {
                            WeaponAttackAnimation.WithProjectedAttack(native, ordered[0], WeaponAttackAnimation.SwingDuration,
                                () => throw new InvalidOperationException("test serialization failure"));
                        }
                        catch (InvalidOperationException ex) when (ex.Message == "test serialization failure") { }
                        WeaponAttackAnimation.WithProjectedAttack(native, null, 0, () =>
                            ctx.AssertEqual((ushort)1, ReadAnimationPacket(native).Animation, "Playback ends in the ready pose"));
                        ctx.AssertEqual(end, round.m_nCurrentAttack, "Presentation never advances the combat cursor");
                        ctx.AssertEqual(onHand, round.m_nOnHandAttacks, "Main-hand budget is intact");
                        ctx.AssertEqual(offHand, round.m_nOffHandAttacks, "Off-hand budget is intact");
                        ctx.AssertEqual(animation, native.m_nAnimation, "Native action animation is restored");
                        for (var i = 0; i < count; i++)
                        {
                            var actual = WeaponAttackAnimation.Roll.Read(round.GetAttack(first + i));
                            ctx.AssertEqual(saved[i] with { Damage = Array.Empty<short>() },
                                actual with { Damage = Array.Empty<short>() }, "Every native attack field is restored");
                            ctx.Assert(saved[i].Damage.SequenceEqual(actual.Damage), "Every damage component is restored");
                        }
                    }
                });
            }
            finally { ResetObservation(); }
        }

        // Exercise the actual engine serializer, including the two-bit attack count.
        // This client object is local to the test and never connects or sends a packet.
        private static unsafe (ushort Animation, byte Count, byte Weapon, ushort Duration, uint Updates) ReadAnimationPacket(CNWSCreature native, uint updates = 4)
        {
            using var client = new CNWSPlayer(0xfffffffe);
            client.m_oidNWSObject = native.m_idSelf;
            using var last = new CLastUpdateObject();
            using var packetMessage = new NativePacketMessage();
            using var packetReader = new NativePacketMessage();
            var message = packetMessage.Message;
            var reader = packetReader.Message;
            message.CreateWriteMessage(1024, 0xffffffff, 1);
            message.WriteGameObjUpdate_UpdateObject(client, native, last, updates, 0);
            byte* bytes = null;
            uint size = 0;
            message.GetWriteMessage(&bytes, &size);
            if (size == 0) throw new InvalidOperationException("Engine produced no animation packet");
            // GetWriteMessage includes the three-byte transport header; the engine
            // removes it before handing incoming payloads to SetReadMessage.
            reader.SetReadMessage(bytes + 3, size - 3, 0xffffffff, 1);
            reader.ReadCHAR(8);
            reader.ReadBYTE(8, 1);
            reader.ReadOBJECTIDServer();
            var actualUpdates = reader.ReadDWORD(32);
            // The fake observer has no network version record. SatisfiesBuild is false,
            // so NWN writes the replacement flag but omits its version-gated payload.
            // ExplicitSwingVariants separately verifies the projected native clip list.
            if ((actualUpdates & 4) == 0) return (0, 0, 0, 0, actualUpdates);
            reader.ReadFLOAT(1f, 32);
            var animation = reader.ReadWORD(16);
            if (animation != 9) return (animation, 0, 0, 0, actualUpdates);
            var count = reader.ReadBYTE(2, 1);
            reader.ReadOBJECTIDServer();
            reader.ReadWORD(16); // Reaction.
            reader.ReadWORD(16); // Reaction duration.
            var duration = reader.ReadWORD(16);
            reader.ReadBYTE(4, 1); // Hit outcome.
            reader.ReadWORD(16); // Special attack type.
            reader.ReadWORD(9); // Native damage feedback.
            reader.ReadBOOL();
            reader.ReadBOOL();
            return (animation, count, reader.ReadBYTE(4, 1), duration, actualUpdates);
        }

        private sealed unsafe class NativePacketMessage : IDisposable
        {
            private void* _memory;
            public CNWSMessage Message { get; }

            public NativePacketMessage()
            {
                // The pinned 8193.37.17 engine writes a derived-class flag at offset 0x68.
                // NWNX_SWIG_DotNET's new_CNWSMessage allocates only 0x68 bytes. Allocate
                // the engine's full 0x70-byte object here; this is a test-only fixture.
                var construct = (delegate* unmanaged<void*, void>)NativeLibrary.GetExport(
                    NativeLibrary.GetMainProgramHandle(), "_ZN11CNWSMessageC1Ev");
                _memory = NativeMemory.AllocZeroed(0x70);
                construct(_memory);
                Message = CNWSMessage.FromPointer(_memory);
            }

            public void Dispose()
            {
                if (_memory == null) return;
                var destruct = (delegate* unmanaged<void*, void>)NativeLibrary.GetExport(
                    NativeLibrary.GetMainProgramHandle(), "_ZN11CNWSMessageD1Ev");
                destruct(_memory);
                NativeMemory.Free(_memory);
                _memory = null;
                Message.Dispose(); // Non-owning SWIG wrapper.
            }
        }

        [NWNEventHandler(ScriptName.OnItemHit)]
        public static void ObserveItemHit()
        {
            if (OBJECT_SELF == _observedAttacker)
                _itemHits.Add(GetSpellCastItem());
        }

        [EngineTest("Dual wield mapped melee weapons retain both hands and isolated accuracy", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task MappedWeaponsParticipate(EngineTestContext ctx)
        {
            var (attacker, target, main, off) = await CreatePair(ctx);
            try
            {
                GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(true);
                _observedAttacker = attacker;
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    foreach (var type in new[] { BaseItem.Kama, BaseItem.Club, BaseItem.LightFlail,
                                 BaseItem.LightHammer, BaseItem.MorningStar, BaseItem.WarHammer })
                    {
                        ItemPlugin.SetBaseItemType(main, type);
                        ctx.Assert(EquipmentPredicates.HasDualWield(attacker), $"Equipped {type} participates in dual wield");
                        AssertAccuracyCountsOnce(ctx, attacker, main, EquipmentSlot.RightHand);
                    }
                });
                _hits.Clear();
                AssignCommand(attacker, () => ActionAttack(target));
                await ctx.WaitUntilAsync(() => _hits.Count >= 2, 10f, "a paired attack with the mapped warhammer");
                ctx.AssertEqual(main, _hits[0].Weapon, "Mapped main hand attacks");
                ctx.AssertEqual(off, _hits[1].Weapon, "Mapped main hand does not hide the off hand");
            }
            finally
            {
                AssignCommand(attacker, () => ClearAllActions());
                ResetObservation();
            }
        }

        [EngineTest("Dual wield accuracy filtering includes creature attack weapons", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task NaturalWeaponAccuracyCountsOnce(EngineTestContext ctx)
        {
            var attacker = ctx.SpawnCreature("kath_hound");
            await ctx.WaitFrameAsync();
            var weapon = GetItemInSlot(InventorySlot.CreatureRight, attacker);
            ctx.Assert(GetIsObjectValid(weapon), "Creature blueprint provides an equipped natural weapon");
            await ctx.ExecuteInCreatureContextAsync(attacker, () =>
            {
                for (var ip = GetFirstItemProperty(weapon); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(weapon))
                    if (GetItemPropertyType(ip) == ItemPropertyType.Accuracy)
                        RemoveItemProperty(weapon, ip);
                ctx.AssertEqual(weapon, GetItemInSlot(InventorySlot.CreatureRight, attacker), "Natural weapon is equipped");
                foreach (var type in Item.CreatureBaseItemTypes)
                {
                    ItemPlugin.SetBaseItemType(weapon, type);
                    AssertAccuracyCountsOnce(ctx, attacker, weapon, EquipmentSlot.CreatureWeaponRight);
                }
            });
        }

        private static void AssertAccuracyCountsOnce(EngineTestContext ctx, uint attacker, uint weapon, EquipmentSlot slot)
        {
            var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker).AsNWSCreature();
            var nativeWeapon = native.m_pInventory.GetItemInSlot((uint)slot);
            var baseline = CombatRating.GetAccuracyNative(native, nativeWeapon);
            var scriptBaseline = CombatRating.GetAccuracy(attacker, weapon, AbilityType.Invalid,
                GameServices.Skill.GetSkillTypeByBaseItem(GetBaseItemType(weapon)));
            var accuracy = ItemPropertyCustom(ItemPropertyType.Accuracy, -1, 5);
            AddItemProperty(DurationType.Permanent, accuracy, weapon);
            ctx.AssertEqual(baseline + 5, CombatRating.GetAccuracyNative(native, nativeWeapon), $"{GetBaseItemType(weapon)} native ACC counts once");
            ctx.AssertEqual(scriptBaseline + 5, CombatRating.GetAccuracy(attacker, weapon, AbilityType.Invalid,
                GameServices.Skill.GetSkillTypeByBaseItem(GetBaseItemType(weapon))), $"{GetBaseItemType(weapon)} script ACC counts once");
            RemoveItemProperty(weapon, accuracy);
        }

        [EngineTest("Dual wield queued placeable batch spends each matching attack charge", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task QueuedPlaceableBatchConsumesCharges(EngineTestContext ctx)
        {
            var (attacker, _, _, _) = await CreatePair(ctx);
            await ctx.ExecuteInCreatureContextAsync(attacker, () =>
            {
                var target = CreateObject(ObjectType.Placeable, "mando_crate", ctx.GetArenaLocation(1f));
                ctx.Track(target);
                ctx.Assert(GetIsObjectValid(target), "Damageable placeable fixture exists");
                SetPlotFlag(target, false);
                ObjectPlugin.SetMaxHitPoints(target, 20000);
                ApplyEffectToObject(DurationType.Instant, EffectHeal(20000), target);
                ctx.SetNPCResources(attacker, 100, 100);
                ctx.SetNPCPerkLevel(attacker, PerkType.PathogenStrike, 1);
                CreaturePlugin.AddFeat(attacker, FeatType.PathogenStrike1);
                ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, FeatType.PathogenStrike1, GetLocation(target)), "Placeable ability queues");
                StatusEffectApplication.ApplyStatusEffect(attacker, attacker,
                    new LimitedHasteStatusEffect(30, 10, SkillType.Vibroknife, EffectIconType.Haste, null), 60f);
                var active = (LimitedHasteStatusEffect)StatusEffect.GetStatusEffect(attacker, typeof(LimitedHasteStatusEffect));
                ResolveCycle(attacker, target, 6);
                ctx.AssertEqual(5, active.RemainingAttacks, "Five ordinary rolls spend charges before the queued impact callback");
            });
            await ctx.WaitUntilAsync(() => !CombatQueuedWeaponAbility.HasQueuedWeaponAbility(attacker), 5f, "the queued placeable hit to consume");
            var remaining = (LimitedHasteStatusEffect)StatusEffect.GetStatusEffect(attacker, typeof(LimitedHasteStatusEffect));
            ctx.AssertEqual(4, remaining.RemainingAttacks, "The queued impact spends the sixth and final batch charge");
            AssignCommand(attacker, () => ClearAllActions());
        }

        [EngineTest("Dual wield reservation accepts ammunition for queued ranged attacks", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task QueuedRangedAbilityAcceptsProjectile(EngineTestContext ctx)
        {
            var attacker = ctx.SpawnCreature("nw_bandit001", -2f);
            var target = ctx.SpawnCreature("nw_rat001", 2f);
            await ctx.WaitFrameAsync();
            var launcher = await ctx.EquipItemAsync(attacker, "npc_eco_rifle", InventorySlot.RightHand);
            // Unlimited-ammunition rifles may equip their own stack during equip processing.
            var ammunition = GetItemInSlot(InventorySlot.Bolts, attacker);
            if (!GetIsObjectValid(ammunition))
                ammunition = await ctx.EquipItemAsync(attacker, "nw_wambo001", InventorySlot.Bolts);
            ctx.ApplyStandardOnHitProperty(ammunition);
            try
            {
                GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(true);
                _observedAttacker = attacker;
                _itemHits.Clear();
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    // Require the projectile to deliver the callback rather than letting the
                    // launcher's own property accidentally mask a broken reservation check.
                    for (var ip = GetFirstItemProperty(launcher); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(launcher))
                        if (GetItemPropertyType(ip) == ItemPropertyType.OnHitCastSpell)
                            RemoveItemProperty(launcher, ip);
                    SetItemStackSize(ammunition, 50);
                    ctx.SuppressNPCNaturalRegen(target);
                    CreatureStat.SetNPCMaxHitPoints(target, 20000, true);
                    ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), target, 60f);
                    ctx.MakeHostile(target);
                    ctx.SetNPCResources(attacker, 100, 100);
                    ctx.SetNPCPerkLevel(attacker, PerkType.Headshot, 1);
                    CreaturePlugin.AddFeat(attacker, FeatType.Headshot1);
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, FeatType.Headshot1, GetLocation(target)), "Headshot queues");
                    ctx.Assert(CombatQueuedWeaponAbility.HasQueuedWeaponAbility(attacker), "Headshot is pending before attacking");
                    ActionAttack(target);
                });
                await ctx.WaitUntilAsync(() => !CombatQueuedWeaponAbility.HasQueuedWeaponAbility(attacker), 15f, "Headshot to consume through its projectile");
                ctx.Assert(_itemHits.Contains(ammunition), "Equipped ammunition delivered item_on_hit");
            }
            finally
            {
                AssignCommand(attacker, () => ClearAllActions());
                ResetObservation();
            }
        }

        [NWNEventHandler(ScriptName.OnSWLORDamage)]
        public static void ObserveWeaponDamage()
        {
            if (OBJECT_SELF != _observedAttacker)
                return;
            _hits.Add((StringToObject(EventsPlugin.GetEventData("WEAPON")),
                (CombatDamageType)int.Parse(EventsPlugin.GetEventData("DAMAGE_TYPE")), DateTime.UtcNow));
        }

        [EngineTest("Dual wield weapon accuracy stays on its own hand and counts once", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task WeaponAccuracyDoesNotLeak(EngineTestContext ctx)
        {
            var attacker = ctx.SpawnCreature("nw_bandit001");
            await ctx.WaitFrameAsync();
            var main = await ctx.EquipItemAsync(attacker, "nw_wswss001", InventorySlot.RightHand);
            var off = await ctx.EquipItemAsync(attacker, "nw_wswss001", InventorySlot.LeftHand);
            await ctx.ExecuteInCreatureContextAsync(attacker, () =>
            {
                var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker).AsNWSCreature();
                var mainWeapon = native.m_pInventory.GetItemInSlot((uint)EquipmentSlot.RightHand);
                var offWeapon = native.m_pInventory.GetItemInSlot((uint)EquipmentSlot.LeftHand);
                var mainBaseline = CombatRating.GetAccuracyNative(native, mainWeapon);
                var offBaseline = CombatRating.GetAccuracyNative(native, offWeapon);
                var mainScriptBaseline = CombatRating.GetAccuracy(attacker, main, AbilityType.Invalid, SkillType.Vibroknife);
                var offScriptBaseline = CombatRating.GetAccuracy(attacker, off, AbilityType.Invalid, SkillType.Vibroknife);

                AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.Accuracy, -1, 5), main);
                AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.Accuracy, -1, 10), off);
                ctx.AssertEqual(mainBaseline + 5, CombatRating.GetAccuracyNative(native, mainWeapon), "Main-hand ACC counts once, excluding off-hand ACC");
                ctx.AssertEqual(offBaseline + 10, CombatRating.GetAccuracyNative(native, offWeapon), "Off-hand ACC counts once, excluding main-hand ACC");
                ctx.AssertEqual(mainScriptBaseline + 5, CombatRating.GetAccuracy(attacker, main, AbilityType.Invalid, SkillType.Vibroknife), "Character-sheet main-hand accuracy agrees");
                ctx.AssertEqual(offScriptBaseline + 10, CombatRating.GetAccuracy(attacker, off, AbilityType.Invalid, SkillType.Vibroknife), "Character-sheet off-hand accuracy agrees");

                TemporaryStatModifier.Add(attacker, StatType.Accuracy, 10, 30f);
                ctx.AssertEqual(mainBaseline + 15, CombatRating.GetAccuracyNative(native, mainWeapon), "Stat-driven accuracy buffs affect the main hand once");
                ctx.AssertEqual(offBaseline + 20, CombatRating.GetAccuracyNative(native, offWeapon), "Stat-driven accuracy buffs affect the off hand once");
                ctx.AssertEqual(mainScriptBaseline + 15, CombatRating.GetAccuracy(attacker, main, AbilityType.Invalid, SkillType.Vibroknife), "Character-sheet main-hand accuracy includes the buff");
                ctx.AssertEqual(offScriptBaseline + 20, CombatRating.GetAccuracy(attacker, off, AbilityType.Invalid, SkillType.Vibroknife), "Character-sheet off-hand accuracy includes the buff");
            });
        }

        [EngineTest("Dual wield native batches retain both weapons through six rolls", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task NativeBatchesUseBothWeapons(EngineTestContext ctx)
        {
            var (attacker, target, main, off) = await CreatePair(ctx);
            try
            {
                GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(true);
                _observedAttacker = attacker;
                foreach (var cycles in new[] { 1, 3 })
                {
                    _hits.Clear();
                    await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                    {
                        var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker).AsNWSCreature();
                        var round = native.m_pcCombatRound;
                        round.StartCombatRound(target);
                        var count = CombatOffHandCycleService.PrepareDualWieldAttacks(round, cycles * 2);
                        StatusEffectCombatEvent.BeginNativeAttackSwing(attacker);
                        try { native.ResolveAttack(target, count, CombatRules.BaseAttackDelayMilliseconds); }
                        finally { StatusEffectCombatEvent.EndNativeAttackSwing(attacker); }
                    });
                    ctx.AssertEqual(cycles * 2, _hits.Count, "Every scheduled hand deals its own damage");
                    ctx.AssertEqual(cycles, _hits.Count(hit => hit.Weapon == main && hit.Type == CombatDamageType.Ice), "Cold main-hand rolls");
                    ctx.AssertEqual(cycles, _hits.Count(hit => hit.Weapon == off && hit.Type == CombatDamageType.Poison), "Poison off-hand rolls");
                    await ctx.DelaySecondsAsync(2f);
                }
            }
            finally { ResetObservation(); }
        }

        [EngineTest("Dual wield commanded attacks resolve both hands on one shared cadence", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task CommandedAttacksUseBothHands(EngineTestContext ctx)
        {
            var (attacker, target, main, off) = await CreatePair(ctx);
            try
            {
                GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(true);
                _hits.Clear();
                _observedAttacker = attacker;
                AssignCommand(attacker, () => ActionAttack(target));
                await ctx.WaitUntilAsync(() => _hits.Count >= 6, 30f, "three real dual-wield attack cycles");
                for (var cycle = 0; cycle < 3; cycle++)
                {
                    var first = _hits[cycle * 2];
                    var second = _hits[cycle * 2 + 1];
                    ctx.AssertEqual(main, first.Weapon, "Each cycle starts with the main hand");
                    ctx.AssertEqual(off, second.Weapon, "Each cycle includes the off hand");
                    ctx.AssertEqual(CombatDamageType.Ice, first.Type, "Main-hand damage retains its type");
                    ctx.AssertEqual(CombatDamageType.Poison, second.Type, "Off-hand damage retains its type");
                    ctx.Assert((second.Time - first.Time).TotalMilliseconds >= 825 &&
                               (second.Time - first.Time).TotalMilliseconds < 1300,
                        "The off-hand hit follows the completed main-hand swing inside the same delay cycle");
                    if (cycle > 0)
                        ctx.Assert((first.Time - _hits[(cycle - 1) * 2].Time).TotalMilliseconds >= CombatRules.BaseAttackDelayMilliseconds,
                            "Paired attacks respect the animation floor between cycles");
                }
            }
            finally
            {
                AssignCommand(attacker, () => ClearAllActions());
                ResetObservation();
            }
        }

        [EngineTest("Dual wield temporary off-hand no-delay proc grants a matching bonus once", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task TemporaryOffHandNoDelayUsesTheOffHand(EngineTestContext ctx)
        {
            var (attacker, target, main, off) = await CreatePair(ctx, "nw_wswls001");
            try
            {
                _hits.Clear();
                _observedAttacker = attacker;
                GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(true);
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    // 140 delay units produce the minimum effective delay without any proc.
                    AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.Delay, -1, 14), main);
                    ctx.AssertEqual(CombatRules.MinimumAttackDelayMilliseconds,
                        CombatRules.CalculateEffectiveAttackDelay(GameServices.CombatAttackTiming.CalculateAttackDelay(attacker)),
                        "Unbuffed attacks are already at the minimum effective delay");
                    GameServices.CombatAttackTiming.ClearAttackSwingDebt(attacker);
                    GameServices.CombatAttackTiming.GrantNextAutoAttackNoDelay(attacker, SkillType.Vibroblade, 30);
                    ctx.Assert(!GameServices.CombatAttackTiming.HasTemporaryNextAutoAttackNoDelay(attacker, SkillType.Vibroknife), "Proc excludes the main-hand skill");
                    ctx.Assert(GameServices.CombatAttackTiming.HasTemporaryNextAutoAttackNoDelay(attacker, SkillType.Vibroblade), "Proc is armed for the off-hand skill");
                    ActionAttack(target);
                });
                await ctx.WaitUntilAsync(() => _hits.Count >= 10, 15f, "the proc's six-roll batch followed by four ordinary rolls");
                var firstBatch = _hits.Take(6).ToList();
                ctx.Assert((firstBatch.Last().Time - firstBatch.First().Time).TotalMilliseconds >= 825 &&
                           (firstBatch.Last().Time - firstBatch.First().Time).TotalMilliseconds < 1300,
                    "Proc rolls resolve with their own hand's animation within one timed cycle");
                ctx.AssertEqual(3, firstBatch.Count(hit => hit.Weapon == main), "Proc batch main-hand rolls");
                ctx.AssertEqual(3, firstBatch.Count(hit => hit.Weapon == off && hit.Type == CombatDamageType.Poison), "Proc grants the extra off-hand roll");
                var nextBatch = _hits.Skip(6).Take(4).ToList();
                ctx.AssertEqual(2, nextBatch.Count(hit => hit.Weapon == off), "Next batch returns to ordinary off-hand cadence");
                ctx.Assert((nextBatch.First().Time - firstBatch.First().Time).TotalMilliseconds >= CombatRules.BaseAttackDelayMilliseconds,
                    "The proc retains the shared time gate");
                ctx.Assert(!GameServices.CombatAttackTiming.HasTemporaryNextAutoAttackNoDelay(attacker, SkillType.Vibroblade), "The one-shot proc was consumed");
            }
            finally
            {
                AssignCommand(attacker, () => ClearAllActions());
                ResetObservation();
            }
        }

        [EngineTest("Dual wield misses consume one limited attack charge per hand", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task MissesConsumeChargesForBothHands(EngineTestContext ctx)
        {
            var (attacker, target, _, _) = await CreatePair(ctx);
            try
            {
                _hits.Clear();
                _observedAttacker = attacker;
                GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(false);
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    var effect = new LimitedHasteStatusEffect(30, 4, SkillType.Vibroknife, EffectIconType.Haste, null);
                    ctx.Assert(StatusEffectApplication.ApplyStatusEffect(attacker, attacker, effect, 60f), "Limited Haste applies");
                    var active = (LimitedHasteStatusEffect)StatusEffect.GetStatusEffect(attacker, typeof(LimitedHasteStatusEffect));
                    ResolveCycle(attacker, target);
                    ctx.AssertEqual(2, active.RemainingAttacks, "Both missed weapon attempts consume a charge");
                    ctx.AssertEqual(0, _hits.Count, "Missed hands do not publish damaging hits");
                });
            }
            finally { ResetObservation(); }
        }

        [EngineTest("Dual wield queued ability replaces one hand while the other still attacks", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task QueuedAbilityLeavesTheOtherHandAvailable(EngineTestContext ctx)
        {
            var (attacker, target, main, off) = await CreatePair(ctx);
            try
            {
                _hits.Clear();
                _observedAttacker = attacker;
                GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(true);
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.SetNPCResources(attacker, 100, 100);
                    ctx.SetNPCPerkLevel(attacker, PerkType.PathogenStrike, 1);
                    CreaturePlugin.AddFeat(attacker, FeatType.PathogenStrike1);
                    ctx.Assert(UsePerkFeat.TryUseAbility(attacker, target, FeatType.PathogenStrike1, GetLocation(target)), "Pathogen Strike queues through normal activation");
                    ctx.Assert(CombatQueuedWeaponAbility.HasQueuedWeaponAbility(attacker), "Pathogen Strike is waiting for a landed hit");
                    ResolveCycle(attacker, target, 6);
                    ctx.AssertEqual(3, _hits.Count(hit => hit.Weapon == off && hit.Type == CombatDamageType.Poison), "All off-hand rolls still deal ordinary poison hits");
                    ctx.AssertEqual(2, _hits.Count(hit => hit.Weapon == main), "Only the first main-hand auto-attack is replaced");
                });
                await ctx.WaitUntilAsync(() => !CombatQueuedWeaponAbility.HasQueuedWeaponAbility(attacker), 5f, "the queued ability to consume once");
            }
            finally
            {
                AssignCommand(attacker, () => ClearAllActions());
                ResetObservation();
            }
        }

        [EngineTest("Dual wield melee deflection checks every weapon roll", Category = "DualWield", TimeoutSeconds = 60f)]
        public static Task MeleeDeflectionChecksEveryRoll(EngineTestContext ctx) =>
            AssertDeflectionChecksEveryRoll(ctx, false);

        [EngineTest("Dual wield shield deflection checks every weapon roll", Category = "DualWield", TimeoutSeconds = 60f)]
        public static Task ShieldDeflectionChecksEveryRoll(EngineTestContext ctx) =>
            AssertDeflectionChecksEveryRoll(ctx, true);

        private static async Task AssertDeflectionChecksEveryRoll(EngineTestContext ctx, bool useShield)
        {
            var (attacker, _, _, _) = await CreatePair(ctx);
            var defender = ctx.SpawnCreature("nw_bandit001", 1f);
            await ctx.WaitFrameAsync();
            await ctx.EquipItemAsync(defender, "nw_wswss001", InventorySlot.RightHand);
            if (useShield)
                await ctx.EquipItemAsync(defender, "qk_shield", InventorySlot.LeftHand);
            try
            {
                GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(true);
                _observedAttacker = attacker;
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    ctx.MakeHostile(defender);
                    ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), defender, 60f);
                    TemporaryStatModifier.Add(defender, StatType.MeleeDeflection, 100, 60f);
                    TemporaryStatModifier.Add(defender, StatType.MeleeDeflectionChanceCap, 100, 60f);
                    if (useShield)
                        TemporaryStatModifier.Add(defender, StatType.ShieldDeflection, 100, 60f);
                    var defenderNative = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(defender).AsNWSCreature();
                    ctx.AssertEqual(useShield ? 0 : 100, CombatRating.GetMeleeDeflectionChanceNative(defenderNative),
                        "Shield replaces melee deflection rather than stacking with it");
                    ctx.AssertEqual(useShield ? CombatRatingService.MaximumShieldDeflectionChance : 0,
                        CombatRating.GetShieldDeflectionChanceNative(defenderNative), "Expected shield deflection chance");

                    var round = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker).AsNWSCreature().m_pcCombatRound;
                    foreach (var attacks in new[] { 2, 6 })
                    {
                        _hits.Clear();
                        // This seed puts the first 32 D100 rolls below the shield's 75% cap.
                        // Resolution is synchronous, so other creatures cannot consume the sequence.
                        Domain.Foundation.Random.SetSeed(7197);
                        var firstAttack = ResolveCycle(attacker, defender, attacks);
                        for (var index = firstAttack; index < firstAttack + attacks; index++)
                            ctx.AssertEqual(2, (int)round.GetAttack(index).m_nAttackResult,
                                $"Roll {index - firstAttack + 1} of {attacks} is independently deflected");
                        ctx.AssertEqual(0, _hits.Count, "Neither hand deals damage through a successful deflection");
                    }
                });
            }
            finally
            {
                Domain.Foundation.Random.ResetSeed();
                AssignCommand(attacker, () => ClearAllActions());
                ResetObservation();
            }
        }

        private static int ResolveCycle(uint attacker, uint target, int attacks = 2)
        {
            var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker).AsNWSCreature();
            var round = native.m_pcCombatRound;
            round.StartCombatRound(target);
            var firstAttack = round.m_nCurrentAttack;
            var count = CombatOffHandCycleService.PrepareDualWieldAttacks(round, attacks);
            StatusEffectCombatEvent.BeginNativeAttackSwing(attacker);
            try { native.ResolveAttack(target, count, CombatRules.BaseAttackDelayMilliseconds); }
            finally { StatusEffectCombatEvent.EndNativeAttackSwing(attacker); }
            return firstAttack;
        }

        [EngineTest("Mixed dual wield uses off-hand haste and consumes only matching charges", Category = "DualWield", TimeoutSeconds = 60f)]
        public static async Task OffHandTimingEffectsParticipate(EngineTestContext ctx)
        {
            var (attacker, target, main, _) = await CreatePair(ctx, "nw_wswls001");
            try
            {
                GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(false);
                await ctx.ExecuteInCreatureContextAsync(attacker, () =>
                {
                    AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.Delay, -1, 30), main);
                    var unbuffedDelay = CombatRules.CalculateEffectiveAttackDelay(GameServices.CombatAttackTiming.CalculateAttackDelay(attacker));
                    var effect = new LimitedHasteStatusEffect(40, 4, SkillType.Vibroblade, EffectIconType.Haste, null);
                    ctx.Assert(StatusEffectApplication.ApplyStatusEffect(attacker, attacker, effect, 60f), "Off-hand haste applies");
                    ctx.AssertEqual(SkillType.Vibroblade, WeaponAttackTiming.GetTimingSkill(attacker),
                        "The off-hand's haste participates in the shared timer");
                    var sheet = GameServices.Content.Create<CharacterSheetViewModel>();
                    typeof(CharacterSheetViewModel).GetField("_target", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(sheet, attacker);
                    var ratings = typeof(CharacterSheetViewModel)
                        .GetProperty("CharacterSheetWeaponRatings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(sheet)!;
                    var timing = (CharacterSheetWeaponTiming)typeof(CharacterSheetWeaponRatings)
                        .GetProperty("CharacterSheetWeaponTiming", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(ratings)!;
                    var delayInfo = timing.GetAttackDelayInfo((ICharacterSheetHost)sheet);
                    var expectedDelay = CombatRules.CalculateEffectiveAttackDelay(GameServices.CombatAttackTiming.CalculateAttackDelay(attacker, 40)) / 1000f;
                    ctx.Assert(expectedDelay < unbuffedDelay / 1000f, "The display fixture has measurably faster off-hand haste");
                    ctx.AssertEqual($"{expectedDelay:0.##}s", delayInfo.Value, "Character sheet uses the off-hand timing effect");
                    var active = (LimitedHasteStatusEffect)StatusEffect.GetStatusEffect(attacker, typeof(LimitedHasteStatusEffect));
                    var budget = WeaponAttackTiming.GetLimitedBudget(attacker, SkillType.Vibroblade, SkillType.Vibroknife, SkillType.Vibroblade, false);
                    ctx.AssertEqual(false, budget.MainHand, "The timing charge excludes the knife");
                    ctx.AssertEqual(true, budget.OffHand, "The timing charge includes the blade");
                    var attacks = GameServices.CombatAttackTiming.ConsumeAttacksPerSwing(attacker, 1000, 1750, false, 1750, 4, 0, 2, budget);
                    ResolveCycle(attacker, target, attacks);
                    ctx.AssertEqual(3, active.RemainingAttacks, "The main-hand knife does not consume the blade's charge");
                    budget = WeaponAttackTiming.GetLimitedBudget(attacker, SkillType.Vibroblade, SkillType.Vibroknife, SkillType.Vibroblade, false);
                    attacks = GameServices.CombatAttackTiming.ConsumeAttacksPerSwing(attacker, 1000, 1750, false, 1750, 3, 0, 2, budget);
                    ctx.AssertEqual(4, attacks, "Fractional haste progress schedules two pairs with only two matching charges");
                    ResolveCycle(attacker, target, attacks);
                    ctx.AssertEqual(1, active.RemainingAttacks, "Both pairs consume only their blade charges");
                });
            }
            finally { ResetObservation(); }
        }

        private static async Task<(uint Attacker, uint Target, uint Main, uint Off)> CreatePair(EngineTestContext ctx, string offResref = "nw_wswss001")
        {
            var attacker = ctx.SpawnCreature("nw_bandit001", -0.5f);
            var target = ctx.SpawnCreature("nw_rat001", 1f);
            await ctx.WaitFrameAsync();
            var main = await ctx.EquipItemAsync(attacker, "nw_wswss001", InventorySlot.RightHand);
            var off = await ctx.EquipItemAsync(attacker, offResref, InventorySlot.LeftHand);
            await ctx.ExecuteInCreatureContextAsync(attacker, () =>
            {
                ConfigureWeapon(main, CombatDamageType.Ice);
                ConfigureWeapon(off, CombatDamageType.Poison);
                ctx.SuppressNPCNaturalRegen(target);
                CreatureStat.SetNPCMaxHitPoints(target, 20000, true);
                ApplyEffectToObject(DurationType.Temporary, EffectCutsceneParalyze(), target, 90f);
                TemporaryStatModifier.Add(target, StatType.MeleeDeflection, -100, 90f);
                ctx.MakeHostile(target);
            });
            return (attacker, target, main, off);
        }

        private static void ConfigureWeapon(uint weapon, CombatDamageType damageType)
        {
            AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.DMG, -1, 20), weapon);
            AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.WeaponDamageType, (int)damageType), weapon);
        }

        private static void ResetObservation()
        {
            GameServices.CombatAbilityHit.SetAutoAttackHitResolutionOverride(null);
            _observedAttacker = OBJECT_INVALID;
            _hits.Clear();
            _itemHits.Clear();
        }
    }
}
