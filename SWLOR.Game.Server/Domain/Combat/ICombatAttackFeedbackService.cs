using NWN.Native.API;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The combat log of a native weapon roll: the attack message each side sees, and the deflection message. Moved from
    /// <c>Native/AttackRollFeedback</c>.
    /// </summary>
    public interface ICombatAttackFeedbackService
    {
        /// <summary>Sends the attack's combat log message to the attacker and to the defender, each worded for that side.</summary>
        void SendAttackFeedback(CNWSCreature attacker, CNWSCreature defender,
            CNWSCombatAttackData pAttackData, int hitRate, SkillType weaponSkillType, DeflectionSource deflectionSource);

        /// <summary>The message a deflection sends to <paramref name="observer"/>: the defender's deflection negates the attacker's attack.</summary>
        string BuildDeflectionFeedback(uint observer, CNWSCreature attacker, CNWSCreature defender, string deflectionName);
    }
}
