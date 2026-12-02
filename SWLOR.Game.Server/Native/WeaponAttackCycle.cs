using NWN.Native.API;
using SWLOR.Game.Server.Domain.Character;
using static SWLOR.Game.Server.Composition.GameServices;
using EquipmentSlot = NWN.Native.API.EquipmentSlot;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using SWLOR.Game.Server.Domain.Items;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// The attack weapon lookup. The dual-wield and paired ranged cycles that used to share this file are
    /// <see cref="SWLOR.Game.Server.Domain.Combat.ICombatOffHandCycleService"/>.
    /// </summary>
    public static class WeaponAttackCycle
    {
        private const int OffHandAttackType = 2;

        /// <summary>
        /// Returns the item a roll strikes with. The engine's off-hand item for a Power Glove pair is the
        /// inert cosmetic glove, so that hand's rolls use the owned glove, like a double weapon's second end.
        /// </summary>
        /// <param name="weaponAttackType">0 infers the current roll's hand; 1 is main hand and 2 is off hand.</param>
        public static CNWSItem GetAttackWeapon(CNWSCreature creature, int weaponAttackType)
        {
            var round = creature.m_pcCombatRound;
            var weapon = round.GetCurrentAttackWeapon(weaponAttackType);
            var hand = weaponAttackType == 0 ? round.GetWeaponAttackType() : weaponAttackType;
            if (hand != OffHandAttackType || !PowerGloveEquipment.IsActivePair(creature.m_idSelf))
                return weapon;
            return creature.m_pInventory.GetItemInSlot((uint)EquipmentSlot.RightHand) ?? weapon;
        }
    }
}
