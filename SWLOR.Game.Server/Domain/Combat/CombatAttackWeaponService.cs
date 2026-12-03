using System;
using System.Collections.Generic;
using System.Threading;
using NWN.Native.API;
using SWLOR.Game.Server.Core;
using EquipmentSlot = NWN.Native.API.EquipmentSlot;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The weapon a native attack roll strikes with, moved from <c>Native/RangedWeaponAttackContext</c> (all but the roll type, now
    /// <see cref="WeaponRollShot"/>), <c>Native/WeaponAttackCycle.GetAttackWeapon</c> and
    /// <c>DamageRollMitigation.ResolveDamagePower</c>. The bodies are the originals with the Power Glove service injected. The
    /// selected profiles and current rolls are instance state of this build, as the statics they were died with their build; the
    /// roll counter is carried across a hot reload.
    /// </summary>
    public class CombatAttackWeaponService : ICombatAttackWeaponService
    {
        private const int OffHandAttackType = 2;

        private sealed class Scope : IDisposable
        {
            private readonly Dictionary<uint, WeaponShotProfile> _weapons;
            private readonly uint _actor;
            private readonly WeaponShotProfile _previous;
            public Scope(Dictionary<uint, WeaponShotProfile> weapons, uint actor, WeaponShotProfile weapon)
            {
                _weapons = weapons;
                _actor = actor;
                _previous = _weapons.GetValueOrDefault(actor);
                _weapons[actor] = weapon;
            }
            public void Dispose()
            {
                if (_previous != null) _weapons[_actor] = _previous;
                else _weapons.Remove(_actor);
            }
        }

        // Carried across a hot reload: the haste trait keeps roll ids in its carried dedup history (OrdinaryAttackHasteState), so a new
        // build must go on from the last id instead of reusing ids from 1.
        [ReloadState(ReloadStateKind.Carried)]
        [ReloadCarriedFrom("SWLOR.Game.Server.Native.RangedWeaponAttackContext", "_nextRoll")]
        private long _nextRoll;
        private readonly Dictionary<uint, WeaponShotProfile> _weapons = new();
        private readonly Dictionary<uint, WeaponRollShot> _rolls = new();

        private readonly IPowerGloveEquipmentService _powerGloveEquipment;

        public CombatAttackWeaponService(IPowerGloveEquipmentService powerGloveEquipment)
        {
            _powerGloveEquipment = powerGloveEquipment;
        }

        public IDisposable SelectProfile(uint actor, WeaponShotProfile weapon) => new Scope(_weapons, actor, weapon);
        public WeaponShotProfile GetProfile(uint actor) => _weapons.GetValueOrDefault(actor);
        public bool IsSimulated(uint actor) => _weapons.ContainsKey(actor);
        public CNWSItem GetWeapon(uint actor, CNWSItem nativeWeapon) =>
            _weapons.TryGetValue(actor, out var weapon)
                ? NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(weapon.Weapon)?.AsNWSItem()
                : nativeWeapon;

        public WeaponRollShot BeginRoll(uint actor, uint weapon, uint target, int attackIndex)
        {
            var roll = new WeaponRollShot { Id = Interlocked.Increment(ref _nextRoll), Weapon = weapon, Target = target, AttackIndex = attackIndex };
            _rolls[actor] = roll;
            return roll;
        }

        public WeaponRollShot GetRoll(uint actor, uint target, int attackIndex) =>
            _rolls.TryGetValue(actor, out var roll) && roll.Target == target && roll.AttackIndex == attackIndex
                ? roll : null;

        public void Clear(uint actor)
        {
            _weapons.Remove(actor);
            _rolls.Remove(actor);
        }

        /// <summary>
        /// Returns the item a roll strikes with. The engine's off-hand item for a Power Glove pair is the
        /// inert cosmetic glove, so that hand's rolls use the owned glove, like a double weapon's second end.
        /// </summary>
        /// <param name="weaponAttackType">0 infers the current roll's hand; 1 is main hand and 2 is off hand.</param>
        public CNWSItem GetAttackWeapon(CNWSCreature creature, int weaponAttackType)
        {
            var round = creature.m_pcCombatRound;
            var weapon = round.GetCurrentAttackWeapon(weaponAttackType);
            var hand = weaponAttackType == 0 ? round.GetWeaponAttackType() : weaponAttackType;
            if (hand != OffHandAttackType || !_powerGloveEquipment.IsActivePair(creature.m_idSelf))
                return weapon;
            return creature.m_pInventory.GetItemInSlot((uint)EquipmentSlot.RightHand) ?? weapon;
        }

        public byte ResolveDamagePower(CNWSCreature attacker, CNWSObject target, int offHand)
        {
            var attack = attacker.m_pcCombatRound.GetAttack(attacker.m_pcCombatRound.m_nCurrentAttack);
            var attackTypeBeforePower = attack.m_nWeaponAttackType;
            if (offHand != 0 && _powerGloveEquipment.IsActivePair(attacker.m_idSelf))
            {
                // The cosmetic left glove carries no enhancement; penetrate with the owned glove's main-hand scope.
                try
                {
                    attack.m_nWeaponAttackType = 1;
                    return attacker.CalculateDamagePower(target, 0);
                }
                finally { attack.m_nWeaponAttackType = attackTypeBeforePower; }
            }

            if (!IsSimulated(attacker.m_idSelf))
                return attacker.CalculateDamagePower(target, offHand);

            try
            {
                // GetWeaponPower prefers the attack-data hand over its boolean argument.
                // Select the companion's native effect scope only for penetration; the
                // borrowed roll remains a ranged launcher everywhere else.
                attack.m_nWeaponAttackType = 2;
                return attacker.CalculateDamagePower(target, 1);
            }
            finally { attack.m_nWeaponAttackType = attackTypeBeforePower; }
        }
    }
}
