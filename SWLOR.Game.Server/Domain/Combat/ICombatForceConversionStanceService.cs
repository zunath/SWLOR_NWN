using NWN.Native.API;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The Force conversion stance (Imbuement Stance) of a native weapon swing: the decision at the attack roll, the upkeep
    /// once the result is known, and the conversion of the damage. Moved from <c>Native/GetDamageRoll</c>; the attack roll,
    /// its settlement and the weapon damage roll call it.
    /// </summary>
    public interface ICombatForceConversionStanceService
    {
        /// <summary>Decides at the attack roll whether this swing converts to Force damage and records the decision on the attacker.</summary>
        void PrepareForceConversionStanceAttack(CNWSCreature attacker, CNWSObject defender, SkillType weaponSkillType);

        /// <summary>Pays the upkeep of a converted swing that landed, and clears the decision of one that did not.</summary>
        void SettleForceConversionStanceAttack(CNWSCreature attacker, CNWSObject defender, bool landed);

        /// <summary>Returns the damage profile as Force damage when this swing's conversion was decided and paid for, and unchanged otherwise.</summary>
        WeaponDamageProfile ApplyForceConversionStance(CNWSCreature attacker, CNWSObject defender, WeaponDamageProfile damageProfile);
    }
}
