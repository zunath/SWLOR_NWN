using System.Collections.Generic;
using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The paired ranged cycle of the attack action, moved from <c>Native/PairedRangedAttackCycle</c> (everything but
    /// <c>ResolveCompanion</c>, which is <see cref="ICombatPairedRangedShotService"/>) and split from the dual-wield off-hand cycle
    /// (<see cref="ICombatOffHandCycleService"/>), whose part it was. The bodies are the originals: the services they reached through
    /// <c>GameServices</c> are injected, and the pending companion table, which was a static field, is this instance's own.
    ///
    /// Paired ranged: budgets the companion as a ranged roll without exposing its carrier to native melee resolution.
    /// </summary>
    public class CombatPairedRangedCycleService : ICombatPairedRangedCycleService
    {
        private sealed record Pending(uint Target, WeaponShotProfile Main, WeaponShotProfile Companion,
            uint Ammunition, bool Unlimited, int AttackIndex, int Count);

        private readonly Dictionary<uint, Pending> PendingHands = new();

        private readonly IStatusEffectCombatEventService _statusEffectCombatEvent;
        private readonly ITwinPistolEquipmentService _twinPistolEquipment;
        private readonly ICombatPairedRangedShotService _pairedRangedShot;
        private readonly ICombatPairedRangedPresentationService _pairedRangedPresentation;
        private readonly ICombatShotProfileService _shotProfile;

        public CombatPairedRangedCycleService(
            IStatusEffectCombatEventService statusEffectCombatEvent,
            ITwinPistolEquipmentService twinPistolEquipment,
            ICombatPairedRangedShotService pairedRangedShot,
            ICombatPairedRangedPresentationService pairedRangedPresentation,
            ICombatShotProfileService shotProfile)
        {
            _statusEffectCombatEvent = statusEffectCombatEvent;
            _twinPistolEquipment = twinPistolEquipment;
            _pairedRangedShot = pairedRangedShot;
            _pairedRangedPresentation = pairedRangedPresentation;
            _shotProfile = shotProfile;
        }

        public void Resolve(CNWSCreature creature, uint target, int attacks, int duration)
        {
            var actor = creature.m_idSelf;
            Cancel(actor);
            var main = _shotProfile.Capture(actor, GetItemInSlot(InventorySlot.RightHand, actor), SkillType.TwinPistol);
            var companion = _shotProfile.Capture(actor, _twinPistolEquipment.GetCompanionWeapon(actor), SkillType.TwinPistol);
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

        /// <summary>The pending companion shot is this part's attack cycle.</summary>
        void IAttackCycleCancellation.CancelAttackCycle(uint actor) => Cancel(actor);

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
