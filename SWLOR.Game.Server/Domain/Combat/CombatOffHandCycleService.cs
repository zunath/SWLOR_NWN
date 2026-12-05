using System.Collections.Generic;
using System.Linq;
using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Native;
using ItemPropertyType = SWLOR.NWN.API.NWScript.Enum.Item.ItemPropertyType;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The off-hand cycles of the attack action, moved from <c>Native/WeaponAttackCycle</c> (everything but
    /// <c>GetAttackWeapon</c>) and <c>Native/PairedRangedAttackCycle</c> (everything but <c>ResolveCompanion</c>, which is
    /// <see cref="ICombatPairedRangedShotService"/>), as Readmes/MaintainabilityRefactorNativeHooks.md plans. The bodies are
    /// the originals: the services they reached through <c>GameServices</c> are injected, and the two pending-hand tables, which
    /// were static fields of the two classes, are this instance's own, so each build has tables of its own as each build's
    /// assembly had its own statics.
    ///
    /// Dual wield: resolves both equipped melee weapons within the existing animation and delay gate.
    /// NWN chooses the off-hand once CurrentAttack reaches OnHandAttacks + AdditionalAttacks
    /// + BonusEffectAttacks. Merely increasing ResolveAttack's count does not select both hands.
    ///
    /// Paired ranged: budgets the companion as a ranged roll without exposing its carrier to native melee resolution.
    /// </summary>
    public class CombatOffHandCycleService : ICombatOffHandCycleService
    {
        private sealed record PendingHand(uint Target, uint MainWeapon, uint OffWeapon,
            int AttackIndex, int Count, int Duration);

        private sealed record Pending(uint Target, WeaponShotProfile Main, WeaponShotProfile Companion,
            uint Ammunition, bool Unlimited, int AttackIndex, int Count);

        private readonly Dictionary<uint, PendingHand> _pendingHands = new();
        private readonly Dictionary<uint, Pending> PendingHands = new();

        private readonly IStatusEffectCombatEventService _statusEffectCombatEvent;
        private readonly IPowerGloveEquipmentService _powerGloveEquipment;
        private readonly ICombatPointService _combatPoint;
        private readonly ISkillService _skill;
        private readonly ILeadershipWeaponHitRecording _abilityAura;
        private readonly ILootService _loot;
        private readonly ITwinPistolEquipmentService _twinPistolEquipment;
        private readonly ICombatPairedRangedShotService _pairedRangedShot;
        private readonly ICombatSwingAnimationService _swingAnimation;
        private readonly ICombatPairedRangedPresentationService _pairedRangedPresentation;
        private readonly IQueuedWeaponAbilityHitListener[] _queuedHitListeners;

        public CombatOffHandCycleService(
            IStatusEffectCombatEventService statusEffectCombatEvent,
            IPowerGloveEquipmentService powerGloveEquipment,
            ICombatPointService combatPoint,
            ISkillService skill,
            ILeadershipWeaponHitRecording abilityAura,
            ILootService loot,
            ITwinPistolEquipmentService twinPistolEquipment,
            ICombatPairedRangedShotService pairedRangedShot,
            ICombatSwingAnimationService swingAnimation,
            ICombatPairedRangedPresentationService pairedRangedPresentation,
            IEnumerable<IQueuedWeaponAbilityHitListener> queuedHitListeners)
        {
            _statusEffectCombatEvent = statusEffectCombatEvent;
            _powerGloveEquipment = powerGloveEquipment;
            _combatPoint = combatPoint;
            _skill = skill;
            _abilityAura = abilityAura;
            _loot = loot;
            _twinPistolEquipment = twinPistolEquipment;
            _pairedRangedShot = pairedRangedShot;
            _swingAnimation = swingAnimation;
            _pairedRangedPresentation = pairedRangedPresentation;
            _queuedHitListeners = queuedHitListeners.ToArray();
        }

        /// <summary>Starts both hands on one time gate, resolving each when its swing begins.</summary>
        public void ResolveDualWield(CNWSCreature creature, uint target, int attacks, int cycleDuration)
        {
            var attacker = creature.m_idSelf;
            CancelPendingHand(attacker);
            var round = creature.m_pcCombatRound;
            var firstAttack = round.m_nCurrentAttack;
            var duration = CombatSwingAnimationService.CalculateSwingDuration(cycleDuration, 2);
            _statusEffectCombatEvent.BeginNativeAttackSwing(attacker);
            try
            {
                creature.ResolveAttack(target, (attacks + 1) / 2, duration);
                _swingAnimation.Capture(creature, firstAttack, cycleDuration, pendingOffHand: true);
                var pending = new PendingHand(target,
                    GetItemInSlot(InventorySlot.RightHand, attacker),
                    EquipmentPredicates.GetOffhandAttackWeapon(attacker),
                    round.m_nCurrentAttack, attacks / 2, duration);
                _pendingHands[attacker] = pending;
                // Module ownership lets this callback release the cycle even if the attacker
                // is destroyed. Retain IDs, never native object pointers, across the delay.
                AssignCommand(GetModule(), () => DelayCommand(
                    (duration + WeaponAttackAnimation.TransitionDuration) / 1000f,
                    () => CompleteOffHand(attacker, pending)));
            }
            catch
            {
                _pendingHands.Remove(attacker);
                _swingAnimation.Cancel(attacker);
                _statusEffectCombatEvent.EndNativeAttackSwing(attacker);
                throw;
            }
        }

        public void CancelPendingHand(uint attacker)
        {
            if (!_pendingHands.Remove(attacker)) return;
            _swingAnimation.Cancel(attacker);
            _statusEffectCombatEvent.EndNativeAttackSwing(attacker);
        }

        private void CompleteOffHand(uint attacker, PendingHand pending)
        {
            if (!_pendingHands.TryGetValue(attacker, out var current) || !ReferenceEquals(current, pending)) return;
            try
            {
                var creature = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attacker)?.AsNWSCreature();
                var target = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(pending.Target)?.AsNWSObject();
                if (!CanCompleteOffHand(creature, target, pending))
                {
                    _swingAnimation.Cancel(attacker);
                    return;
                }

                var round = creature.m_pcCombatRound;
                creature.SetAnimation(9);
                round.SetRoundPaused(1, attacker);
                round.SetPauseTimer(pending.Duration);
                creature.ResolveAttack(pending.Target, pending.Count, pending.Duration);
                _swingAnimation.CompleteOffHand(creature, pending.AttackIndex);
                DeliverPowerGloveOffHandHits(creature, pending);
            }
            catch
            {
                _swingAnimation.Cancel(attacker);
                throw;
            }
            finally
            {
                _pendingHands.Remove(attacker);
                _statusEffectCombatEvent.EndNativeAttackSwing(attacker);
            }
        }

        /// <summary>
        /// The engine fires on-hit item properties from its own off-hand item, which for a Power Glove pair is the
        /// cosmetic glove. Deliver the owned glove's on-hit event for each landed off-hand roll instead.
        /// </summary>
        private void DeliverPowerGloveOffHandHits(CNWSCreature creature, PendingHand pending)
        {
            var attacker = creature.m_idSelf;
            var glove = pending.MainWeapon;
            if (pending.OffWeapon != glove || !_powerGloveEquipment.IsActivePair(attacker) ||
                !GetItemHasItemProperty(glove, ItemPropertyType.OnHitCastSpell)) return;
            var round = creature.m_pcCombatRound;
            for (var index = pending.AttackIndex; index < round.m_nCurrentAttack; index++)
            {
                if (!ResolveAttackRoll.IsSuccessfulAttackResult(round.GetAttack(index).m_nAttackResult)) continue;
                _combatPoint.RecordWeaponAttackPoint(attacker, pending.Target, glove, _skill.GetWeaponSkill(attacker, glove));
                _abilityAura.RecordLeadershipWeaponHit(attacker, pending.Target);
                _loot.RecordWeaponHitFindBonuses(attacker, pending.Target);
                foreach (var listener in _queuedHitListeners)
                    listener.ResolveQueuedWeaponAbilityHit(attacker, pending.Target, glove);
            }
        }

        private bool CanCompleteOffHand(CNWSCreature creature, CNWSObject target, PendingHand pending)
        {
            if (creature == null || target == null || creature.GetDead() != 0 ||
                creature.GetIsPCDying() != 0 || target.GetDead() != 0 ||
                target.AsNWSCreature()?.GetIsPCDying() == 1 ||
                (creature.m_nAIState & 0x84) != 0x84 ||
                creature.m_pcCombatRound?.m_nCurrentAttack != pending.AttackIndex ||
                !WeaponAttackAnimation.HasQueuedAttack(creature, pending.Target) ||
                !_swingAnimation.IsPlaying(creature) ||
                GetItemInSlot(InventorySlot.RightHand, creature.m_idSelf) != pending.MainWeapon ||
                EquipmentPredicates.GetOffhandAttackWeapon(creature.m_idSelf) != pending.OffWeapon)
                return false;

            var area = creature.GetArea();
            if (area == null || area != target.GetArea()) return false;
            var visibility = creature.GetVisibleListElement(pending.Target);
            if (visibility != null && (visibility.m_nSanctuary == 1 ||
                visibility.m_bInvisible == 1 && visibility.m_bHeard == 0 && visibility.m_bSeen == 0))
                return false;
            if (visibility == null && creature.m_bPlayerCharacter == 1 && target.AsNWSCreature() != null)
                return false;
            var range = creature.MaxAttackRange(pending.Target) + 0.01f;
            var x = creature.m_vPosition.x - target.m_vPosition.x;
            var y = creature.m_vPosition.y - target.m_vPosition.y;
            var z = creature.m_vPosition.z - target.m_vPosition.z;
            return x * x + y * y + z * z <= range * range &&
                creature.CheckAttackClearLineToTarget(pending.Target, target.m_vPosition, area) != 0;
        }

        public static int PrepareDualWieldAttacks(CNWSCombatRound round, int attacks)
        {
            attacks = Math.Clamp(attacks, 2, CombatRules.MaxAttacksPerSwing * 2);
            // GetAttack has 50 slots; leave the final slot available for the engine's
            // post-roll cursor. Ordinary rounds restart well before reaching this bound.
            attacks = Math.Min(attacks, 49 - round.m_nCurrentAttack);
            if (attacks < 2)
                return 0;

            // An odd final roll can result from a single remaining no-delay charge.
            round.m_nOnHandAttacks = round.m_nCurrentAttack + (attacks + 1) / 2;
            round.m_nOffHandAttacks = attacks / 2;
            round.m_nAdditionalAttacks = 0;
            round.m_nBonusEffectAttacks = 0;
            round.m_nOffHandAttacksTaken = 0;
            round.m_nExtraAttacksTaken = 0;
            return attacks;
        }

        public void Resolve(CNWSCreature creature, uint target, int attacks, int duration)
        {
            var actor = creature.m_idSelf;
            Cancel(actor);
            var main = WeaponShotProfile.Capture(actor, GetItemInSlot(InventorySlot.RightHand, actor), SkillType.TwinPistol);
            var companion = WeaponShotProfile.Capture(actor, _twinPistolEquipment.GetCompanionWeapon(actor), SkillType.TwinPistol);
            var ammunition = GetItemInSlot(InventorySlot.Bullets, actor);
            var unlimited = creature.m_bMagicalBulletsEquipped != 0;
            var round = creature.m_pcCombatRound;
            // GetAttack owns fifty slots. Keep the post-roll cursor and the borrowed
            // companion slot inside that native buffer, including unusual haste batches.
            attacks = Math.Clamp(attacks, 0, CombatRules.MaxAttacksPerSwing * 2);
            var mainCapacity = Math.Max(0, 49 - round.m_nCurrentAttack);
            attacks = Math.Min(attacks, mainCapacity * 2);
            // Native ranged ammunition may be debited after ResolveAttack returns.
            // Reserve its share before scheduling the companion instead of treating
            // that still-visible stack as fresh ammunition for the second launcher.
            if (!unlimited)
                attacks = Math.Min(attacks, GetIsObjectValid(ammunition) ? GetItemStackSize(ammunition) : 0);
            if (attacks == 0) return;
            _statusEffectCombatEvent.BeginNativeAttackSwing(actor);
            try
            {
                var mainAttacks = (attacks + 1) / 2;
                // Every native roll belongs to the real launcher. The carrier never selects a hand.
                round.m_nOnHandAttacks = round.m_nCurrentAttack + mainAttacks;
                round.m_nOffHandAttacks = 0;
                round.m_nAdditionalAttacks = 0;
                round.m_nBonusEffectAttacks = 0;
                round.m_nOffHandAttacksTaken = 0;
                round.m_nExtraAttacksTaken = 0;
                creature.ResolveAttack(target, mainAttacks, duration);
                var pending = new Pending(target, main, companion, ammunition, unlimited,
                    round.m_nCurrentAttack, attacks / 2);
                PendingHands[actor] = pending;
                if (pending.Count == 0)
                {
                    Finish(actor, pending);
                    return;
                }
                // The companion fires later in this swing, so its source moves while clients have time to see it.
                _pairedRangedPresentation.Park(actor);
                AssignCommand(GetModule(), () => DelayCommand(CompanionDelaySeconds(duration), () => Finish(actor, pending)));
            }
            catch
            {
                PendingHands.Remove(actor);
                _statusEffectCombatEvent.EndNativeAttackSwing(actor);
                throw;
            }
        }

        /// <summary>
        /// The client stretches the paired clip across the whole swing, so the companion keeps the
        /// clip position it has at the 1,750 ms floor instead of firing while slower arms still rise.
        /// </summary>
        public static float CompanionDelaySeconds(int swingMilliseconds) =>
            .45f * Math.Max(CombatRules.BaseAttackDelayMilliseconds, swingMilliseconds) / CombatRules.BaseAttackDelayMilliseconds;

        public bool HasPendingCompanion(uint actor) => PendingHands.ContainsKey(actor);

        public void Cancel(uint actor)
        {
            if (PendingHands.Remove(actor)) _statusEffectCombatEvent.EndNativeAttackSwing(actor);
        }

        /// <summary>
        /// Drops a destroyed actor's pending companion shot and the native attack cycle it held open, without
        /// touching the destroyed object or applying the cycle's deferred effects.
        /// </summary>
        public void ForgetDestroyed(uint actor)
        {
            if (PendingHands.Remove(actor)) _statusEffectCombatEvent.ForgetDestroyedNativeAttackSwing(actor);
        }

        private void Finish(uint actor, Pending pending)
        {
            if (!PendingHands.TryGetValue(actor, out var current) || !ReferenceEquals(current, pending)) return;
            try
            {
                for (var count = 0; count < pending.Count; count++)
                {
                    var creature = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(actor)?.AsNWSCreature();
                    var target = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(pending.Target)?.AsNWSObject();
                    if (!CanLaunch(creature, target, pending) || !ConsumeAmmunition(creature, pending)) break;
                    _pairedRangedShot.ResolveCompanion(creature, target, pending.Companion);
                }
            }
            finally
            {
                PendingHands.Remove(actor);
                _statusEffectCombatEvent.EndNativeAttackSwing(actor);
            }
        }

        private bool CanLaunch(CNWSCreature creature, CNWSObject target, Pending pending)
        {
            if (creature == null || target == null || creature.GetDead() != 0 || creature.GetIsPCDying() != 0 ||
                target.GetDead() != 0 || target.AsNWSCreature()?.GetIsPCDying() == 1 ||
                (creature.m_nAIState & 0x84) != 0x84 || creature.m_pcCombatRound == null ||
                creature.m_pcCombatRound.m_nCurrentAttack != pending.AttackIndex ||
                !WeaponAttackAnimation.HasQueuedAttack(creature, pending.Target) ||
                !_twinPistolEquipment.IsActivePair(creature.m_idSelf) ||
                GetItemInSlot(InventorySlot.RightHand, creature.m_idSelf) != pending.Main.Weapon ||
                _twinPistolEquipment.GetCompanionWeapon(creature.m_idSelf) != pending.Companion.Weapon ||
                !pending.Main.IsUnchanged() || !pending.Companion.IsUnchanged()) return false;
            var area = creature.GetArea();
            if (area == null || area != target.GetArea()) return false;
            var visible = creature.GetVisibleListElement(pending.Target);
            if (visible != null && (visible.m_nSanctuary == 1 ||
                visible.m_bInvisible == 1 && visible.m_bSeen == 0 && visible.m_bHeard == 0)) return false;
            if (visible == null && creature.m_bPlayerCharacter == 1 && target.AsNWSCreature() != null) return false;
            var range = creature.MaxAttackRange(pending.Target) + .01f;
            var delta = GetPosition(creature.m_idSelf) - GetPosition(pending.Target);
            return delta.LengthSquared() <= range * range &&
                creature.CheckAttackClearLineToTarget(pending.Target, target.m_vPosition, area) != 0;
        }

        private static bool ConsumeAmmunition(CNWSCreature creature, Pending pending)
        {
            if (pending.Unlimited) return creature.m_bMagicalBulletsEquipped != 0;
            var ammunition = GetItemInSlot(InventorySlot.Bullets, creature.m_idSelf);
            if (ammunition != pending.Ammunition || !GetIsObjectValid(ammunition)) return false;
            var quantity = GetItemStackSize(ammunition);
            if (quantity <= 0) return false;
            if (quantity == 1) DestroyObject(ammunition);
            else SetItemStackSize(ammunition, quantity - 1);
            return true;
        }
    }
}
