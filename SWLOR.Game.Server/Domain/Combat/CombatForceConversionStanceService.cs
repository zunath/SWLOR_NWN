using NWN.Native.API;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;
using ObjectType = NWN.Native.API.ObjectType;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The Force conversion stance of a native weapon swing, moved from <c>Native/GetDamageRoll</c>: the decision made at the
    /// attack roll, the upkeep paid once the result is known, and the conversion of the damage profile. The bodies are the
    /// originals with the stat service injected.
    /// </summary>
    public class CombatForceConversionStanceService : ICombatForceConversionStanceService
    {
        private const string ForceConversionAttackIndex = "FORCE_CONVERSION_ATTACK_INDEX";
        private const string ForceConversionAttackTarget = "FORCE_CONVERSION_ATTACK_TARGET";

        private readonly IStatService _stat;
        private readonly ICombatQueuedWeaponAbilityService _queuedWeaponAbility;

        public CombatForceConversionStanceService(
            IStatService stat,
            ICombatQueuedWeaponAbilityService queuedWeaponAbility)
        {
            _stat = stat;
            _queuedWeaponAbility = queuedWeaponAbility;
        }

        // Decide at the attack-roll boundary; SettleForceConversionStanceAttack pays once the result
        // is known. Damage can be queried speculatively or repeatedly for one swing, so it must only
        // read the conversion decision made here.
        public void PrepareForceConversionStanceAttack(
            CNWSCreature attacker,
            CNWSObject defender,
            SkillType weaponSkillType)
        {
            DeleteLocalInt(attacker.m_idSelf, ForceConversionAttackIndex);
            DeleteLocalObject(attacker.m_idSelf, ForceConversionAttackTarget);

            if (defender.m_nObjectType != (int)ObjectType.Creature)
                return;

            var conversion = _stat.GetStatAdjustment(attacker.m_idSelf, StatType.StanceHostileAutoAttackForceConversion);
            if (conversion <= 0)
                return;

            // Weapon abilities apply their own combat impact and suppress the auto-attack; do not convert/charge them.
            if (_queuedWeaponAbility.HasQueuedWeaponAbility(attacker.m_idSelf, weaponSkillType, attacker.m_pcCombatRound.m_nCurrentAttack))
                return;

            // Not enough FP to pay the upkeep: the swing stays its normal type and no FP is spent.
            var fpCost = _stat.GetStatAdjustment(attacker.m_idSelf, StatType.StanceHostileAutoAttackFPCost);
            if (fpCost > 0 && _stat.GetCurrentFP(attacker.m_idSelf) < fpCost)
                return;

            // Offset the index so an absent local (zero) cannot match the first attack.
            SetLocalInt(attacker.m_idSelf, ForceConversionAttackIndex, attacker.m_pcCombatRound.m_nCurrentAttack + 1);
            SetLocalObject(attacker.m_idSelf, ForceConversionAttackTarget, defender.m_idSelf);
        }

        // Only a landed swing pays the upkeep. A miss or deflection deals no damage, so its
        // conversion is cleared without charging FP.
        public void SettleForceConversionStanceAttack(
            CNWSCreature attacker,
            CNWSObject defender,
            bool landed)
        {
            if (GetLocalInt(attacker.m_idSelf, ForceConversionAttackIndex) != attacker.m_pcCombatRound.m_nCurrentAttack + 1 ||
                GetLocalObject(attacker.m_idSelf, ForceConversionAttackTarget) != defender.m_idSelf)
                return;

            if (!landed)
            {
                DeleteLocalInt(attacker.m_idSelf, ForceConversionAttackIndex);
                DeleteLocalObject(attacker.m_idSelf, ForceConversionAttackTarget);
                return;
            }

            var fpCost = _stat.GetStatAdjustment(attacker.m_idSelf, StatType.StanceHostileAutoAttackFPCost);
            if (fpCost > 0)
                _stat.ReduceFP(attacker.m_idSelf, fpCost);
        }

        public WeaponDamageProfile ApplyForceConversionStance(
            CNWSCreature attacker,
            CNWSObject defender,
            WeaponDamageProfile damageProfile)
        {
            if (GetLocalInt(attacker.m_idSelf, ForceConversionAttackIndex) != attacker.m_pcCombatRound.m_nCurrentAttack + 1 ||
                GetLocalObject(attacker.m_idSelf, ForceConversionAttackTarget) != defender.m_idSelf)
                return damageProfile;

            return new WeaponDamageProfile(CombatDamageType.Force, damageProfile.Damage, damageProfile.HasItemDamage);
        }
    }
}
