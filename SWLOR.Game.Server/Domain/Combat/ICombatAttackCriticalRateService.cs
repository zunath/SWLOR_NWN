using NWN.Native.API;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The critical rate inputs of a native weapon roll: the attacker's rate modifier and the weapon skill rank the rate is
    /// built on. Moved from <c>Native/AttackRollCritical</c>; <see cref="ICombatAttackCriticalService"/> rolls with them.
    /// </summary>
    public interface ICombatAttackCriticalRateService
    {
        /// <summary>The attacker's critical rate adjustment: the stat, the skill and the sundered target.</summary>
        int CalculateCriticalRateModifier(CNWSCreature attacker, CNWSCreature defender, SkillType skillType);

        /// <summary>The rank of the weapon's skill for the attacker: a player's saved rank, or an NPC's skill or level.</summary>
        int GetCriticalSkillRank(CNWSCreature attacker, CNWSItem weapon);
    }
}
