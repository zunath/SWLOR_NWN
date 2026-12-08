using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using static SWLOR.Game.Server.Composition.GameServices;
using SWLOR.Game.Server.Composition;

namespace SWLOR.Game.Server.Feature
{
    public static class TwinPistolCombatLifecycle
    {
        [NWNEventHandler(ScriptName.OnModuleEquip)]
        public static void OnEquip()
        {
            var actor = GetPCItemLastEquippedBy();
            var item = GetPCItemLastEquipped();
            if (item == GetItemInSlot(InventorySlot.RightHand, actor) || item == GetItemInSlot(InventorySlot.LeftHand, actor))
                ClearEquipment(actor);
        }

        [NWNEventHandler(ScriptName.OnModuleUnequip)]
        public static void OnUnequip()
        {
            var item = GetPCItemLastUnequipped();
            var type = GetBaseItemType(item);
            if (type == BaseItem.CompanionPistol || Item.IsAttackWeaponType(type) || Item.ShieldBaseItemTypes.Contains(type))
                ClearEquipment(GetPCItemLastUnequippedBy());
        }

        [NWNEventHandler(ScriptName.OnAreaExit)]
        public static void OnAreaExit() => ClearCombat(GetExitingObject());

        [NWNEventHandler(ScriptName.OnModuleDeath)]
        public static void OnDeath() => ClearCombat(GetLastPlayerDied(), CombatRecordInterruptCause.Died);

        [NWNEventHandler(ScriptName.OnModuleDying)]
        public static void OnDying()
        {
            var actor = GetLastPlayerDying();
            var activationId = AbilityImpactState.GetActiveAbilityActivationId(actor);
            // Let fatal-damage protection settle without canceling a replacement cast.
            DelayCommand(0f, () =>
            {
                if (!GetIsObjectValid(actor) || AbilityImpactState.GetActiveAbilityActivationId(actor) != activationId)
                    return;
                if (GetIsDead(actor) || GetCurrentHitPoints(actor) <= 0)
                    ClearCombat(actor, CombatRecordInterruptCause.Died);
                else if (!string.IsNullOrWhiteSpace(activationId))
                    TwinPistolAbility.Cancel(actor);
            });
        }

        [NWNEventHandler(ScriptName.OnCreatureDeathAfter)]
        public static void OnCreatureDeath() => ClearCombat(OBJECT_SELF, CombatRecordInterruptCause.Died);

        // Area despawns destroy creatures without firing death or player-exit events.
        [NWNEventHandler(ScriptName.OnObjectDestroyed)]
        public static void OnDestroyed()
        {
            var actor = OBJECT_SELF;
            CombatAttackWeapon.Clear(actor);
            PairedRangedTraits.ForgetDestroyed(actor);
            TwinPistolAbility.ForgetDestroyed(actor);
            CombatPairedRangedCycle.ForgetDestroyed(actor);
            // The presentation anchors are separate objects; destroy them with their owner.
            CombatPairedRangedPresentation.Release(actor);
        }

        [PlayerSession(PlayerReload.LogoutOnly,
            "Ends channels and forgets in-flight shots; those go with the old build and expire within a round.")]
        [NWNEventHandler(ScriptName.OnModuleExit)]
        public static void OnExit()
        {
            var actor = GetExitingObject();
            ClearCombat(actor);
            PairedRangedTraits.ClearActor(actor);
        }

        [NWNEventHandler(ScriptName.OnIntervalPC6Seconds)]
        public static void Reconcile()
        {
            var actor = OBJECT_SELF;
            if (GetIsDead(actor) || GetCurrentHitPoints(actor) <= 0) ClearCombat(actor, CombatRecordInterruptCause.Died);
            else if (!GetIsInCombat(actor) && string.IsNullOrWhiteSpace(AbilityImpactState.GetActiveAbilityActivationId(actor)) &&
                     !CombatQueuedWeaponAbility.HasQueuedWeaponAbility(actor) && !TwinPistolAbility.HasActiveActivation(actor))
                ClearCombat(actor);
            else PairedRangedTraits.Reconcile(actor);
        }

        private static void ClearCombat(uint actor, CombatRecordInterruptCause cause = CombatRecordInterruptCause.Other)
        {
            CombatPairedRangedCycle.Cancel(actor);
            TwinPistolAbility.Cancel(actor, cause);
            CombatAttackWeapon.Clear(actor);
            PairedRangedTraits.ClearCombatState(actor);
            TwinPistolMastery.ClearTrialState(actor);
            GameServices.CombatAttackTiming.ClearAttackSwingDebt(actor);
        }

        private static void ClearEquipment(uint actor)
        {
            CombatPairedRangedCycle.Cancel(actor);
            TwinPistolAbility.Cancel(actor);
            CombatAttackWeapon.Clear(actor);
            TwinPistolMastery.RecordTargetChange(actor, OBJECT_INVALID);
            GameServices.CombatAttackTiming.ClearAttackSwingDebt(actor);
        }
    }
}
