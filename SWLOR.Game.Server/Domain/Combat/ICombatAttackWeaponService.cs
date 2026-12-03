using System;
using NWN.Native.API;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The weapon a native attack roll strikes with: a simulated launcher's profile (selected without changing native equipment),
    /// the current roll of each attacker, the attack weapon of a hand (the owned glove of a Power Glove pair's off hand) and the
    /// damage power of a swing. Moved from <c>Native/RangedWeaponAttackContext</c>, <c>WeaponAttackCycle.GetAttackWeapon</c> and
    /// <c>DamageRollMitigation.ResolveDamagePower</c>. The attack roll, damage roll, mitigation and shot parts reach it; the
    /// content that ends a pistol's combat and the engine tests reach the instance through <c>GameServices.CombatAttackWeapon</c>.
    /// </summary>
    public interface ICombatAttackWeaponService
    {
        /// <summary>Selects a simulated launcher's profile for the actor until the returned scope is disposed.</summary>
        IDisposable SelectProfile(uint actor, WeaponShotProfile weapon);

        /// <summary>Returns the profile a simulated launcher selected for the actor, or null.</summary>
        WeaponShotProfile GetProfile(uint actor);

        /// <summary>True while a simulated launcher's profile is selected for the actor.</summary>
        bool IsSimulated(uint actor);

        /// <summary>Returns the selected launcher's item for the actor, or <paramref name="nativeWeapon"/> when none is selected.</summary>
        CNWSItem GetWeapon(uint actor, CNWSItem nativeWeapon);

        /// <summary>Starts the actor's roll (a new, higher id) and makes it the actor's current one.</summary>
        WeaponRollShot BeginRoll(uint actor, uint weapon, uint target, int attackIndex);

        /// <summary>Returns the actor's current roll when it was rolled for this target and attack index, else null.</summary>
        WeaponRollShot GetRoll(uint actor, uint target, int attackIndex);

        /// <summary>Forgets the actor's selected profile and current roll.</summary>
        void Clear(uint actor);

        /// <summary>
        /// Returns the item a roll strikes with. The engine's off-hand item for a Power Glove pair is the inert cosmetic glove, so that
        /// hand's rolls use the owned glove, like a double weapon's second end.
        /// </summary>
        /// <param name="creature">The attacker.</param>
        /// <param name="weaponAttackType">0 infers the current roll's hand; 1 is main hand and 2 is off hand.</param>
        CNWSItem GetAttackWeapon(CNWSCreature creature, int weaponAttackType);

        /// <summary>The damage power the engine uses for the attacker's current swing against the target, in the hand the roll struck with.</summary>
        byte ResolveDamagePower(CNWSCreature attacker, CNWSObject target, int offHand);
    }
}
