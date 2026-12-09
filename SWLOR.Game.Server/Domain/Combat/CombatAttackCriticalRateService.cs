using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using Player = SWLOR.Game.Server.Entity.Player;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The critical rate inputs of a native weapon roll, moved from <c>Native/AttackRollCritical</c>
    /// (<c>CalculateCriticalRateModifier</c> and <c>GetCriticalSkillRank</c>, now public). The bodies are the originals with the
    /// services they reached through <c>GameServices</c> injected.
    /// </summary>
    public class CombatAttackCriticalRateService : ICombatAttackCriticalRateService
    {
        private readonly IStatService _stat;
        private readonly ICombatDamageModifiersService _damageModifiers;
        private readonly ICombatAbilityHitAdjustmentService _abilityHitAdjustment;
        private readonly ISkillWeaponService _skillWeapon;
        private readonly IDBService _db;

        public CombatAttackCriticalRateService(
            IStatService stat,
            ICombatDamageModifiersService damageModifiers,
            ICombatAbilityHitAdjustmentService abilityHitAdjustment,
            ISkillWeaponService skillWeapon,
            IDBService db)
        {
            _stat = stat;
            _damageModifiers = damageModifiers;
            _abilityHitAdjustment = abilityHitAdjustment;
            _skillWeapon = skillWeapon;
            _db = db;
        }

        public int CalculateCriticalRateModifier(CNWSCreature attacker, CNWSCreature defender, SkillType skillType)
        {
            var criticalModifier = _stat.GetStatAdjustment(attacker.m_idSelf, StatType.CriticalRatePercentAdjustment);
            criticalModifier += _damageModifiers.GetSkillCriticalRatePercentAdjustment(attacker.m_idSelf, skillType);
            criticalModifier += _abilityHitAdjustment.GetCriticalRateAgainstSunderedTargetAdjustment(attacker.m_idSelf, defender.m_idSelf);

            Log.Write(LogGroup.Attack, $"SWLOR crit rate modifier: {criticalModifier}");

            return criticalModifier;
        }

        public int GetCriticalSkillRank(CNWSCreature attacker, CNWSItem weapon)
        {
            var skillType = weapon == null
                ? SkillType.Invalid
                : _skillWeapon.GetWeaponSkill(attacker.m_idSelf, weapon.m_idSelf);

            if (attacker.m_bPlayerCharacter == 1 && !GetIsDMPossessed(attacker.m_idSelf))
            {
                if (skillType == SkillType.Invalid)
                    return 0;

                var playerId = attacker.m_pUUID.GetOrAssignRandom().ToString();
                var dbPlayer = _db.Get<Player>(playerId);

                return dbPlayer?.Skills.TryGetValue(skillType, out var skill) == true
                    ? skill.Rank
                    : 0;
            }

            var npcStats = _stat.GetNPCStatsNative(attacker);

            return skillType != SkillType.Invalid && npcStats.Skills.TryGetValue(skillType, out var skillRank)
                ? skillRank
                : npcStats.Level;
        }
    }
}
